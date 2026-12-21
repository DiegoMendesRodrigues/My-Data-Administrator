using System.Text.Json;
using System.Text.Json.Serialization;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Modeling;

/// <summary>
/// The model file as deterministic JSON (ADR-MDA-025): tables ordered by schema and name, columns in ordinal
/// order, properties in declaration order, <c>null</c> left out, LF line ends. It never holds a credential or an
/// address: a snapshot only carries the dialect, the server version and the database name.
/// </summary>
internal sealed class SchemaModelSerializer : ISchemaModelSerializer
{
    private const string Kind = "mda-physical-model";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string Serialize(SchemaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var ordered = snapshot with
        {
            Tables = [.. snapshot.Tables.OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal)],
        };
        return JsonSerializer.Serialize(new ModelFile(ISchemaModelSerializer.FormatVersion, Kind, ordered), Options) + "\n";
    }

    public Result<SchemaSnapshot> Deserialize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ModelFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ModelFile>(text, Options);
        }
        catch (JsonException)
        {
            return Invalid;
        }

        if (file?.Model is null || file.Kind != Kind)
        {
            return Invalid;
        }

        if (file.FormatVersion != ISchemaModelSerializer.FormatVersion)
        {
            return Error.Validation("model.format_unsupported", $"The model file has format version {file.FormatVersion}; this version of the application reads version {ISchemaModelSerializer.FormatVersion}.");
        }

        var model = file.Model;
        if (string.IsNullOrWhiteSpace(model.Dialect))
        {
            return Invalid;
        }

        return model with
        {
            Tables = [.. (model.Tables ?? []).Select(Normalize)],
            Warnings = model.Warnings ?? [],
        };
    }

    private static Error Invalid { get; } = Error.Validation("model.invalid", "The file is not a valid model file.");

    private static SchemaTable Normalize(SchemaTable table) => table with
    {
        Columns = table.Columns ?? [],
        UniqueKeys = table.UniqueKeys ?? [],
        ForeignKeys = table.ForeignKeys ?? [],
        Indexes = table.Indexes ?? [],
        Checks = table.Checks ?? [],
    };

    private sealed record ModelFile(int FormatVersion, string Kind, SchemaSnapshot Model);
}
