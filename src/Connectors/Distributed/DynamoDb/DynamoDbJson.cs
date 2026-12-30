using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.DynamoDBv2.Model;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Items in DynamoDB JSON (<c>{"name":{"S":"ana"}}</c>), which keeps every type (ADR-MDA-102). Reading is strict: anything that
/// is not exactly this shape is refused.
/// </summary>
internal static class DynamoDbJson
{
    /// <summary>Largest item, as text, that can be edited.</summary>
    public const int MaxTextBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string Write(IReadOnlyDictionary<string, AttributeValue> item, bool indented)
    {
        var node = new JsonObject();
        foreach (var (name, value) in item)
        {
            node[name] = Node(value);
        }

        return node.ToJsonString(indented ? Indented : null);
    }

    public static JsonNode Node(AttributeValue value)
    {
        if (value.NULL == true)
        {
            return new JsonObject { ["NULL"] = true };
        }

        if (value.S is not null)
        {
            return new JsonObject { ["S"] = value.S };
        }

        if (value.N is not null)
        {
            return new JsonObject { ["N"] = value.N };
        }

        if (value.IsBOOLSet)
        {
            return new JsonObject { ["BOOL"] = value.BOOL };
        }

        if (value.B is not null)
        {
            return new JsonObject { ["B"] = Convert.ToBase64String(value.B.ToArray()) };
        }

        if (value.SS is { Count: > 0 })
        {
            return new JsonObject { ["SS"] = new JsonArray([.. value.SS.Select(s => (JsonNode?)JsonValue.Create(s))]) };
        }

        if (value.NS is { Count: > 0 })
        {
            return new JsonObject { ["NS"] = new JsonArray([.. value.NS.Select(s => (JsonNode?)JsonValue.Create(s))]) };
        }

        if (value.BS is { Count: > 0 })
        {
            return new JsonObject { ["BS"] = new JsonArray([.. value.BS.Select(b => (JsonNode?)JsonValue.Create(Convert.ToBase64String(b.ToArray())))]) };
        }

        if (value.IsLSet)
        {
            return new JsonObject { ["L"] = new JsonArray([.. value.L.Select(v => (JsonNode?)Node(v))]) };
        }

        var map = new JsonObject();
        foreach (var (name, child) in value.M ?? [])
        {
            map[name] = Node(child);
        }

        return new JsonObject { ["M"] = map };
    }

    /// <summary>An item from its text; <c>null</c> when it is not valid DynamoDB JSON.</summary>
    public static Dictionary<string, AttributeValue>? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var item = new Dictionary<string, AttributeValue>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name.Length == 0 || Value(property.Value) is not { } value)
                {
                    return null;
                }

                item[property.Name] = value;
            }

            return item.Count == 0 ? null : item;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static AttributeValue? Value(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var properties = element.EnumerateObject().ToList();
        if (properties.Count != 1)
        {
            return null;
        }

        var (type, content) = (properties[0].Name, properties[0].Value);
        switch (type)
        {
            case "S" when content.ValueKind == JsonValueKind.String:
                return new AttributeValue { S = content.GetString() };
            case "N" when content.ValueKind == JsonValueKind.String && IsNumber(content.GetString()):
                return new AttributeValue { N = content.GetString() };
            case "BOOL" when content.ValueKind is JsonValueKind.True or JsonValueKind.False:
                return new AttributeValue { BOOL = content.GetBoolean() };
            case "NULL" when content.ValueKind == JsonValueKind.True:
                return new AttributeValue { NULL = true };
            case "B" when content.ValueKind == JsonValueKind.String && content.TryGetBytesFromBase64(out var bytes):
                return new AttributeValue { B = new MemoryStream(bytes) };
            case "SS" or "NS" when content.ValueKind == JsonValueKind.Array && content.GetArrayLength() > 0:
                var texts = new List<string>();
                foreach (var entry in content.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.String || (type == "NS" && !IsNumber(entry.GetString())))
                    {
                        return null;
                    }

                    texts.Add(entry.GetString()!);
                }

                return type == "SS" ? new AttributeValue { SS = texts } : new AttributeValue { NS = texts };
            case "BS" when content.ValueKind == JsonValueKind.Array && content.GetArrayLength() > 0:
                var blobs = new List<MemoryStream>();
                foreach (var entry in content.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.String || !entry.TryGetBytesFromBase64(out var blob))
                    {
                        return null;
                    }

                    blobs.Add(new MemoryStream(blob));
                }

                return new AttributeValue { BS = blobs };
            case "L" when content.ValueKind == JsonValueKind.Array:
                var list = new List<AttributeValue>();
                foreach (var entry in content.EnumerateArray())
                {
                    if (Value(entry) is not { } child)
                    {
                        return null;
                    }

                    list.Add(child);
                }

                return new AttributeValue { L = list, IsLSet = true };
            case "M" when content.ValueKind == JsonValueKind.Object:
                var map = new Dictionary<string, AttributeValue>(StringComparer.Ordinal);
                foreach (var property in content.EnumerateObject())
                {
                    if (Value(property.Value) is not { } child)
                    {
                        return null;
                    }

                    map[property.Name] = child;
                }

                return new AttributeValue { M = map, IsMSet = true };
            default:
                return null;
        }
    }

    private static bool IsNumber(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number);
}
