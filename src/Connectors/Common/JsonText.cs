using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Reads JSON typed by the user before it is written to a server: bounded and without repeated names.</summary>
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
}
