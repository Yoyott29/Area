using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class MathService
{
    public static IServiceCollection AddMathService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("math", "Calcul", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#EF4444",
            Icon = null,
            Description = "Évalue une expression arithmétique, sans appel réseau.",
        });
        return services.AddNode<CalculateReaction>();
    }
}

public sealed record CalculateParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(200, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Expression avec nombres, + - * / et parenthèses"), Display(Prompt = "(12 + 3) * 4 / 5")] string Expression);

public sealed record CalculateOutput([property: Description("Résultat du calcul")] double Result);

public sealed class CalculateReaction : Reaction<CalculateParams, CalculateOutput>
{
    public override string Type => "math.calculate";

    public override string Description => "Calcule une expression arithmétique.";

    protected override Task<CalculateOutput> ExecuteAsync(CalculateParams p, ReactionContext ctx, CancellationToken ct)
    {
        var parser = new Parser(p.Expression);
        var result = parser.Parse();
        if (double.IsNaN(result) || double.IsInfinity(result))
        {
            throw new PermanentNodeException("math_error", "The result is not a finite number.");
        }
        return Task.FromResult(new CalculateOutput(result));
    }

    /// <summary>Recursive descent: expr = term (('+'|'-') term)*, term = factor (('*'|'/') factor)*, factor = '-' factor | number | '(' expr ')'.</summary>
    private sealed class Parser(string text)
    {
        private int _pos;

        public double Parse()
        {
            var value = Expr(0);
            SkipSpaces();
            if (_pos != text.Length) throw Error($"Unexpected character '{text[_pos]}'.");
            return value;
        }

        private double Expr(int depth)
        {
            var left = Term(depth);
            while (true)
            {
                SkipSpaces();
                if (Take('+')) left += Term(depth);
                else if (Take('-')) left -= Term(depth);
                else return left;
            }
        }

        private double Term(int depth)
        {
            var left = Factor(depth);
            while (true)
            {
                SkipSpaces();
                if (Take('*')) left *= Factor(depth);
                else if (Take('/'))
                {
                    var right = Factor(depth);
                    if (right == 0) throw Error("Division by zero.");
                    left /= right;
                }
                else return left;
            }
        }

        private double Factor(int depth)
        {
            if (depth > 50) throw Error("Expression is nested too deeply.");
            SkipSpaces();
            if (Take('-')) return -Factor(depth + 1);
            if (Take('+')) return Factor(depth + 1);
            if (Take('('))
            {
                var inner = Expr(depth + 1);
                SkipSpaces();
                if (!Take(')')) throw Error("Missing closing parenthesis.");
                return inner;
            }
            var start = _pos;
            while (_pos < text.Length && (char.IsAsciiDigit(text[_pos]) || text[_pos] == '.')) _pos++;
            if (start == _pos || !double.TryParse(text.AsSpan(start, _pos - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n))
            {
                throw Error(_pos < text.Length ? $"Unexpected character '{text[_pos]}'." : "Unexpected end of expression.");
            }
            return n;
        }

        private bool Take(char c)
        {
            if (_pos < text.Length && text[_pos] == c) { _pos++; return true; }
            return false;
        }

        private void SkipSpaces()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++;
        }

        private static PermanentNodeException Error(string message) => new("math_error", message);
    }
}
