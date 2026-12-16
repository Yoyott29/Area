using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Jint;
using Jint.Native;
using Jint.Runtime;
using Jint.Runtime.Interop;

namespace Area.Connectors.Logic;

/// <summary>
/// Runs user JavaScript (core.code, code conditions) in Jint with no CLR access and hard limits:
/// 2 s, 16 MB, 200k statements, 64 nested calls, strict mode. Every earlier output is a global
/// named by node id (trigger, shape...), plus $input. Errors become code_error with the line.
/// </summary>
public static partial class JsSandbox
{
    /// <summary>Key of the merged parent outputs in a context's outputs; also the JS global's name.</summary>
    public const string InputKey = "$input";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    public const long MemoryLimit = 16 * 1024 * 1024;
    public const int MaxStatements = 200_000;
    public const int MaxRecursion = 64;
    public const int MaxOutputChars = 256 * 1024;

    /// <summary>The result of a core.code run: what the code returned, as an object, and the console lines.</summary>
    public sealed record CodeResult(JsonObject Output, IReadOnlyList<string> Logs);

    /// <summary>
    /// Evaluates a boolean expression ("trigger.title.length > 10") with JS truthiness. Statements
    /// with their own return, which do not parse as an expression, run as a function body.
    /// </summary>
    public static bool EvaluateBoolean(string expression, IReadOnlyDictionary<string, JsonElement> outputs, CancellationToken ct = default)
    {
        var body = "return (" + expression + "\n);";
        if (ReturnStatement().IsMatch(expression) && !Parses(body))
        {
            body = expression;
        }
        var logs = new List<string>();
        return Execute(body, outputs, null, logs, ct, value => TypeConverter.ToBoolean(value));
    }

    /// <summary>
    /// Runs a function body. Its return value becomes the output: an object as is, anything else
    /// wrapped as { result }. console.log lines are returned in Logs.
    /// </summary>
    /// <param name="input">The $input global; null: outputs["$input"], else the last output.</param>
    public static CodeResult Run(string code, IReadOnlyDictionary<string, JsonElement> outputs, JsonElement? input = null, CancellationToken ct = default)
    {
        var logs = new List<string>();
        var output = Execute(code, outputs, input, logs, ct, (value, engine) => ToObject(value, engine));
        return new CodeResult(output, logs);
    }

    private static T Execute<T>(string body, IReadOnlyDictionary<string, JsonElement> outputs, JsonElement? input,
        List<string> logs, CancellationToken ct, Func<JsValue, T> read) =>
        Execute(body, outputs, input, logs, ct, (value, _) => read(value));

    private static T Execute<T>(string body, IReadOnlyDictionary<string, JsonElement> outputs, JsonElement? input,
        List<string> logs, CancellationToken ct, Func<JsValue, Engine, T> read)
    {
        using var engine = new Engine(options =>
        {
            options.Strict();
            options.TimeoutInterval(Timeout);
            options.LimitMemory(MemoryLimit);
            options.MaxStatements(MaxStatements);
            options.LimitRecursion(MaxRecursion);
            options.CancellationToken(ct);
        });

        try
        {
            var parser = new Jint.Native.Json.JsonParser(engine);
            foreach (var (name, value) in outputs)
            {
                if (name == InputKey)
                {
                    continue;
                }
                TrySet(engine, name, parser.Parse(value.GetRawText()));
            }

            var given = input ?? (outputs.TryGetValue(InputKey, out var merged) ? merged
                : outputs.Count > 0 ? outputs.Last().Value : (JsonElement?)null);
            TrySet(engine, InputKey, given is { } i ? parser.Parse(i.GetRawText()) : JsValue.Null);

            var console = new JsObject(engine);
            console.Set("log", new ClrFunction(engine, "log", (_, args) =>
            {
                if (logs.Count < 200)
                {
                    var line = string.Join(" ", args.Select(a => Describe(engine, a)));
                    logs.Add(line.Length > 2000 ? line[..2000] + "…" : line);
                }
                return JsValue.Undefined;
            }));
            TrySet(engine, "console", console);

            // Line 1 of the user's code is line 2 of the script: the wrapper's first line is subtracted in errors.
            var result = engine.Evaluate(Wrap(body));
            return read(result, engine);
        }
        catch (PermanentNodeException)
        {
            throw;
        }
        catch (JavaScriptException e)
        {
            var line = e.Location.Start.Line - 1;
            var message = AnonymousLocation().Replace(e.Message, "").Trim();
            throw new PermanentNodeException("code_error", line > 0 ? $"Line {line}: {message}" : message);
        }
        catch (TimeoutException)
        {
            throw new PermanentNodeException("code_error", $"The code ran longer than {Timeout.TotalSeconds:0} s.");
        }
        catch (MemoryLimitExceededException)
        {
            throw new PermanentNodeException("code_error", "The code used more than 16 MB of memory.");
        }
        catch (StatementsCountOverflowException)
        {
            throw new PermanentNodeException("code_error", $"The code ran more than {MaxStatements} statements (endless loop?).");
        }
        catch (RecursionDepthOverflowException)
        {
            throw new PermanentNodeException("code_error", $"The code nested more than {MaxRecursion} function calls.");
        }
        catch (ExecutionCanceledException)
        {
            throw new OperationCanceledException(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Syntax errors (Acornima) and anything else the engine reports.
            throw new PermanentNodeException("code_error", SyntaxMessage(e));
        }
    }

    private static bool Parses(string body)
    {
        try
        {
            Engine.PrepareScript(Wrap(body), strict: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string Wrap(string body) => "(function () {\n" + body + "\n})()";

    private static void TrySet(Engine engine, string name, JsValue value)
    {
        try
        {
            engine.SetValue(name, value);
        }
        catch (Exception)
        {
            // A node id that is a read-only global (NaN, undefined...): skipped.
        }
    }

    private static JsonObject ToObject(JsValue value, Engine engine)
    {
        if (value.IsObject() && !value.IsArray() && value is not Jint.Native.Function.Function)
        {
            if (Serialize(engine, value) is JsonObject obj)
            {
                return obj;
            }
        }
        var node = value.IsUndefined() ? null : Serialize(engine, value);
        return new JsonObject { ["result"] = node };
    }

    private static JsonNode? Serialize(Engine engine, JsValue value)
    {
        var json = new Jint.Native.Json.JsonSerializer(engine).Serialize(value, JsValue.Undefined, JsValue.Undefined);
        if (!json.IsString())
        {
            return null;
        }
        var text = json.AsString();
        if (text.Length > MaxOutputChars)
        {
            throw new PermanentNodeException("code_error", $"The returned value is larger than {MaxOutputChars / 1024} KB.");
        }
        return JsonNode.Parse(text);
    }

    private static string Describe(Engine engine, JsValue value)
    {
        if (value.IsString())
        {
            return value.AsString();
        }
        if (value.IsUndefined())
        {
            return "undefined";
        }
        try
        {
            var json = new Jint.Native.Json.JsonSerializer(engine).Serialize(value, JsValue.Undefined, JsValue.Undefined);
            return json.IsString() ? json.AsString() : value.ToString();
        }
        catch (JavaScriptException)
        {
            return value.ToString();
        }
    }

    private static string SyntaxMessage(Exception e)
    {
        // Acornima reports "Line 3: Unexpected token" with the wrapper's line count.
        var match = LinePrefix().Match(e.Message);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var line))
        {
            var rest = AnonymousLocation().Replace(e.Message[match.Length..], "").Trim();
            return $"Line {Math.Max(1, line - 1)}: {rest}";
        }
        return AnonymousLocation().Replace(e.Message, "").Trim();
    }

    [GeneratedRegex(@"\breturn\b")]
    private static partial Regex ReturnStatement();

    [GeneratedRegex(@"^Line (\d+):")]
    private static partial Regex LinePrefix();

    [GeneratedRegex(@"\s*\(<anonymous>:\d+:\d+\)")]
    private static partial Regex AnonymousLocation();
}
