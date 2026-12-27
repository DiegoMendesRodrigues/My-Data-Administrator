using System.Text.Encodings.Web;
using System.Text.Json;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.Projects;

/// <summary>Reading and writing of <c>mda-project.json</c>: deterministic, small, and limited when read.</summary>
internal static class ProjectManifestJson
{
    internal const int MaxBytes = 1024 * 1024;
    internal const int MaxConnections = 100;
    internal const int MaxScripts = 5_000;

    internal static Error Invalid() => Error.Validation("project.manifest_invalid", "The project file is not valid.");

    public static Result<ProjectManifest> Parse(ReadOnlyMemory<byte> content)
    {
        try
        {
            if (content.Span.StartsWith("\uFEFF"u8))
            {
                content = content[3..];
            }

            using var document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            var version = root.GetProperty("formatVersion").GetInt32();
            var name = Text(root, "name");
            var connections = Items(root, "connections", MaxConnections)
                .Select(c => new ProjectConnectionAlias(Text(c, "alias"), Text(c, "connectorId")))
                .ToArray();
            var scripts = Items(root, "scripts", MaxScripts)
                .Select(s => new ProjectScript(Text(s, "path"), Text(s, "connection")))
                .ToArray();
            return version < 1 ? Invalid() : new ProjectManifest(name, connections, scripts) { FormatVersion = version };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return Invalid();
        }
    }

    private static string Text(JsonElement element, string property)
    {
        var value = element.GetProperty(property).GetString();
        return value is { Length: > 0 and <= 1_024 } && !value.Any(char.IsControl) ? value : throw new FormatException(property);
    }

    private static JsonElement[] Items(JsonElement root, string property, int limit)
    {
        if (!root.TryGetProperty(property, out var array))
        {
            return [];
        }

        return array.GetArrayLength() <= limit ? [.. array.EnumerateArray()] : throw new FormatException(property);
    }

    public static byte[] Write(ProjectManifest manifest)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(
            stream,
            new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("formatVersion", ProjectManifest.CurrentVersion);
            writer.WriteString("name", manifest.Name);
            writer.WriteStartArray("connections");
            foreach (var connection in manifest.Connections.OrderBy(c => c.Alias, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("alias", connection.Alias);
                writer.WriteString("connectorId", connection.ConnectorId);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("scripts");
            foreach (var script in manifest.Scripts.OrderBy(s => s.Path, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("path", script.Path);
                writer.WriteString("connection", script.Connection);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }
}
