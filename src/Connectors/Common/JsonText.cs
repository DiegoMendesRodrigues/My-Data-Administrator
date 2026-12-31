using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>The JSON a connector reads from the user, compares and writes: bounded and without repeated names when typed.</summary>
public static class JsonText
{
    /// <summary>The object, or <c>null</c> when the text is empty, too large or not one JSON object.</summary>
    public static JsonObject? ParseObject(string? text, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > maxBytes)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The top-level fields that differ, with the JSON of each side; <c>null</c> is a field, or a document, that does not exist.</summary>
    /// <param name="original">Document as it was read; null when it is new.</param>
    /// <param name="edited">Document as it will be; null when it is deleted.</param>
    public static List<DocumentFieldChange> Changes(JsonObject? original, JsonObject? edited)
    {
        var names = (original?.Select(p => p.Key) ?? []).Union(edited?.Select(p => p.Key) ?? [], StringComparer.Ordinal);
        var changes = new List<DocumentFieldChange>();
        foreach (var name in names)
        {
            var before = FieldText(original, name);
            var after = FieldText(edited, name);
            if (before != after)
            {
                changes.Add(new DocumentFieldChange(name, before, after));
            }
        }

        return changes;
    }

    /// <summary>The text of one JSON object. The writer escapes every value, so none can change the structure.</summary>
    /// <param name="members">Writes the members, between the braces.</param>
    public static string WriteObject(Action<Utf8JsonWriter> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            members(json);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string? FieldText(JsonObject? document, string name) =>
        document is not null && document.TryGetPropertyValue(name, out var value) ? value?.ToJsonString() ?? "null" : null;
}
