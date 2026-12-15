using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Area.Abstractions;

/// <summary>
/// Typed base of every node: turns the JSON parameters into <typeparamref name="TParams"/>
/// and checks its DataAnnotations ([Required], [Range], [RegularExpression]...).
/// </summary>
public abstract class NodeBase<TParams, TOutput> : INodeType
    where TParams : class
    where TOutput : class
{
    public abstract string Type { get; }

    public string ServiceId => Type.Split('.')[0];

    public abstract NodeKind Kind { get; }

    public abstract string Description { get; }

    public Type ParametersType => typeof(TParams);

    public Type OutputType => typeof(TOutput);

    public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => Validate(parameters, out _);

    /// <summary>Parses and validates the parameters at run time (after {{ references }} are resolved).</summary>
    protected TParams Bind(JsonElement parameters)
    {
        var errors = Validate(parameters, out var bound);
        if (errors.Count > 0)
        {
            // The run step stores invalid_params as its error code; the message keeps each field's sentence.
            var details = string.Join("; ", errors.Select(e => e.Path == "" ? e.Message : $"{e.Path} : {e.Message}"));
            throw new PermanentNodeException(ValidationCodes.InvalidParams, details);
        }
        return bound!;
    }

    private static List<ValidationError> Validate(JsonElement parameters, out TParams? bound)
    {
        bound = null;
        try
        {
            bound = parameters.Deserialize<TParams>(NodeJson.Options);
        }
        catch (JsonException e)
        {
            // System.Text.Json explains in English: keep its path, say it in French.
            var path = e.Path?.TrimStart('$', '.') ?? "";
            return IsNull(parameters, path)
                ? [new ValidationError(path, ValidationCodes.MissingField, string.Format(ValidationMessages.Required, path),
                    ValidationParams.Of((ValidationParams.Field, path)))]
                : [new ValidationError(path, ValidationCodes.InvalidJson, ValidationMessages.WrongJsonType,
                    path == "" ? null : ValidationParams.Of((ValidationParams.Field, path)))];
        }
        if (bound is null)
        {
            return [new ValidationError("", ValidationCodes.InvalidParams, ValidationMessages.ParamsMissing)];
        }

        // One attribute at a time rather than Validator.TryValidateObject: the attribute that failed
        // decides the code, and a ValidationResult does not say which one it was.
        var errors = new List<ValidationError>();
        foreach (var property in typeof(TParams).GetProperties())
        {
            var attributes = property.GetCustomAttributes(typeof(ValidationAttribute), inherit: true)
                .Cast<ValidationAttribute>()
                .ToList();
            if (attributes.Count == 0)
            {
                continue;
            }

            var key = NodeJson.ToKey(property.Name);
            var value = property.GetValue(bound);

            // [Required] first, like the framework: a missing field gets no other error.
            if (attributes.OfType<RequiredAttribute>().FirstOrDefault() is { } required)
            {
                if (!HasValue(parameters, key))
                {
                    errors.Add(new ValidationError(key, ValidationCodes.MissingField, required.FormatErrorMessage(key),
                        ValidationParams.Of((ValidationParams.Field, key))));
                    continue;
                }
                if (!required.IsValid(value))
                {
                    errors.Add(new ValidationError(key, ValidationCodes.EmptyValue, string.Format(ValidationMessages.Empty, key),
                        ValidationParams.Of((ValidationParams.Field, key))));
                    continue;
                }
            }

            foreach (var attribute in attributes.Where(a => a is not RequiredAttribute))
            {
                if (!attribute.IsValid(value))
                {
                    errors.Add(new ValidationError(key, CodeOf(attribute), attribute.FormatErrorMessage(key), ParamsOf(attribute, key)));
                }
            }
        }
        return errors;
    }

    private static string CodeOf(ValidationAttribute attribute) => attribute switch
    {
        RangeAttribute => ValidationCodes.OutOfRange,
        StringLengthAttribute or MinLengthAttribute or MaxLengthAttribute or LengthAttribute => ValidationCodes.OutOfRange,
        RegularExpressionAttribute or EmailAddressAttribute or UrlAttribute => ValidationCodes.BadFormat,
        AllowedValuesAttribute or DeniedValuesAttribute => ValidationCodes.NotAllowed,
        _ => ValidationCodes.InvalidParams,
    };

    // The values of the attribute's message: the field, then its bounds or its accepted values.
    // A bound left at its type's limit, as in Range(1, int.MaxValue), is not a bound for the user.
    private static IReadOnlyDictionary<string, string> ParamsOf(ValidationAttribute attribute, string key)
    {
        var values = new List<(string, object)> { (ValidationParams.Field, key) };
        switch (attribute)
        {
            case RangeAttribute range:
                values.Add((ValidationParams.Unit, ValidationParams.Number));
                values.Add((ValidationParams.Min, range.Minimum));
                if (range.Maximum is not (int.MaxValue or double.MaxValue))
                {
                    values.Add((ValidationParams.Max, range.Maximum));
                }
                break;
            case StringLengthAttribute length:
                values.Add((ValidationParams.Unit, ValidationParams.Characters));
                if (length.MinimumLength > 0)
                {
                    values.Add((ValidationParams.Min, length.MinimumLength));
                }
                values.Add((ValidationParams.Max, length.MaximumLength));
                break;
            case MinLengthAttribute length:
                values.Add((ValidationParams.Unit, ValidationParams.Characters));
                values.Add((ValidationParams.Min, length.Length));
                break;
            case MaxLengthAttribute length:
                values.Add((ValidationParams.Unit, ValidationParams.Characters));
                values.Add((ValidationParams.Max, length.Length));
                break;
            case LengthAttribute length:
                values.Add((ValidationParams.Unit, ValidationParams.Characters));
                values.Add((ValidationParams.Min, length.MinimumLength));
                values.Add((ValidationParams.Max, length.MaximumLength));
                break;
            case AllowedValuesAttribute allowed:
                values.Add((ValidationParams.Allowed, string.Join(", ", allowed.Values)));
                break;
        }
        return ValidationParams.Of([.. values]);
    }

    // Present and not null. Case-insensitive, like the binding (JsonSerializerDefaults.Web).
    private static bool HasValue(JsonElement parameters, string key) =>
        parameters.ValueKind == JsonValueKind.Object
        && parameters.EnumerateObject().Any(p =>
            string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind != JsonValueKind.Null);

    // A top-level key whose value is null: the binder refuses it as a type error, but it is a missing field.
    private static bool IsNull(JsonElement parameters, string key) =>
        key != ""
        && parameters.ValueKind == JsonValueKind.Object
        && parameters.EnumerateObject().Any(p =>
            string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Null);
}

/// <summary>Base class of an action. Implement <see cref="PollAsync(TParams, TriggerContext, CancellationToken)"/>.</summary>
public abstract class Trigger<TParams, TOutput> : NodeBase<TParams, TOutput>, ITriggerNode
    where TParams : class
    where TOutput : class
{
    public sealed override NodeKind Kind => NodeKind.Trigger;

    public virtual TimeSpan DefaultPollInterval => TimeSpan.FromSeconds(60);

    public Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct) =>
        PollAsync(Bind(ctx.Parameters), ctx, ct);

    protected abstract Task<PollResult> PollAsync(TParams parameters, TriggerContext ctx, CancellationToken ct);

    /// <summary>Builds an event whose output is guaranteed to match the declared <typeparamref name="TOutput"/>.</summary>
    protected static TriggerEvent Event(string key, TOutput output) => new(key, output);
}

/// <summary>Base class of a reaction. Implement <see cref="ExecuteAsync(TParams, ReactionContext, CancellationToken)"/>.</summary>
public abstract class Reaction<TParams, TOutput> : NodeBase<TParams, TOutput>, IReactionNode
    where TParams : class
    where TOutput : class
{
    public sealed override NodeKind Kind => NodeKind.Reaction;

    public async Task<System.Text.Json.Nodes.JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
    {
        var output = await ExecuteAsync(Bind(ctx.Parameters), ctx, ct);
        return JsonSerializer.SerializeToNode(output, NodeJson.Options)!.AsObject();
    }

    protected abstract Task<TOutput> ExecuteAsync(TParams parameters, ReactionContext ctx, CancellationToken ct);
}
