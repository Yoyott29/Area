using System.Collections;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using Area.Abstractions;

namespace Area.Core.Catalog;

/// <summary>Turns the parameter and output records of a node into what about.json publishes.</summary>
public static class Schemas
{
    private static readonly JsonSchemaExporterOptions ExporterOptions = new()
    {
        TreatNullObliviousAsNonNullable = true,
        TransformSchemaNode = AddAnnotations,
    };

    /// <summary>JSON Schema of the parameters, including the DataAnnotations the builder needs.</summary>
    public static JsonNode Parameters(Type parametersType) =>
        NodeJson.Options.GetJsonSchemaAsNode(parametersType, ExporterOptions);

    /// <summary>Keys a node publishes, usable as {{ node_id.key }} in later nodes.</summary>
    public static IReadOnlyList<OutputDoc> Outputs(Type outputType) =>
        NodeJson.Options.GetTypeInfo(outputType).Properties
            .Select(p => new OutputDoc(p.Name, JsonTypeName(p.PropertyType), Attribute<DescriptionAttribute>(p)?.Description))
            .ToList();

    private static JsonNode AddAnnotations(JsonSchemaExporterContext ctx, JsonNode schema)
    {
        if (schema is not JsonObject obj)
        {
            return schema;
        }

        if (ctx.TypeInfo.Kind == JsonTypeInfoKind.Object)
        {
            var required = ctx.TypeInfo.Properties
                .Where(p => Attribute<RequiredAttribute>(p) is not null)
                .Select(p => (JsonNode?)p.Name)
                .ToArray();
            if (required.Length > 0)
            {
                obj["required"] = new JsonArray(required);
            }
        }

        if (ctx.PropertyInfo is { } property)
        {
            if (Attribute<DescriptionAttribute>(property) is { } description)
            {
                obj["description"] = description.Description;
            }
            if (Attribute<DefaultValueAttribute>(property) is { Value: { } defaultValue })
            {
                obj["default"] = JsonSerializer.SerializeToNode(defaultValue, defaultValue.GetType());
            }
            if (Attribute<AllowedValuesAttribute>(property) is { } allowed)
            {
                obj["enum"] = new JsonArray(allowed.Values.Where(v => v is not null)
                    .Select(v => JsonSerializer.SerializeToNode(v, v!.GetType())).ToArray());
            }
            if (Attribute<DataTypeAttribute>(property) is { } dataType)
            {
                var format = dataType.DataType switch
                {
                    DataType.MultilineText => "textarea",
                    DataType.Password => "password",
                    DataType.Url => "uri",
                    DataType.EmailAddress => "email",
                    DataType.Custom => dataType.CustomDataType,
                    _ => null,
                };
                if (format is not null)
                {
                    obj["format"] = format;
                }
            }
            if (Attribute<DisplayAttribute>(property) is { } display)
            {
                if (display.GetPrompt() is { } prompt)
                {
                    obj["placeholder"] = prompt;
                }
                if (display.GetName() is { } title)
                {
                    obj["title"] = title;
                }
            }
            if (Attribute<RegularExpressionAttribute>(property) is { } regex)
            {
                obj["pattern"] = regex.Pattern;
            }
            if (Attribute<RangeAttribute>(property) is { } range)
            {
                obj["minimum"] = JsonSerializer.SerializeToNode(range.Minimum);
                obj["maximum"] = JsonSerializer.SerializeToNode(range.Maximum);
            }
            if (Attribute<StringLengthAttribute>(property) is { } length)
            {
                obj["maxLength"] = length.MaximumLength;
                if (length.MinimumLength > 0)
                {
                    obj["minLength"] = length.MinimumLength;
                }
            }
        }
        return obj;
    }

    private static T? Attribute<T>(JsonPropertyInfo property) where T : Attribute =>
        property.AttributeProvider?.GetCustomAttributes(typeof(T), inherit: true).OfType<T>().FirstOrDefault();

    private static string JsonTypeName(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string) || type == typeof(DateTimeOffset) || type == typeof(DateTime) || type == typeof(Guid))
        {
            return "string";
        }
        if (type == typeof(bool))
        {
            return "boolean";
        }
        if (type == typeof(int) || type == typeof(long) || type == typeof(short))
        {
            return "integer";
        }
        if (type == typeof(double) || type == typeof(float) || type == typeof(decimal))
        {
            return "number";
        }

        var element = type.IsArray ? type.GetElementType()
            : type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type) ? type.GetGenericArguments()[0]
            : null;
        return element is null ? "object" : $"array<{JsonTypeName(element)}>";
    }
}
