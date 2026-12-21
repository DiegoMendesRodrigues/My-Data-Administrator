using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>
/// Reads and writes the model file (<c>*.mdamodel.json</c>, ADR-MDA-025): a versioned, deterministic JSON text
/// (stable order, LF line ends, indented) so that a Git diff of two versions of a model is clean.
/// </summary>
public interface ISchemaModelSerializer
{
    /// <summary>The extension of a model file, with the dot.</summary>
    const string FileExtension = ".mdamodel.json";

    /// <summary>The format version this serializer writes and reads.</summary>
    const int FormatVersion = 1;

    /// <summary>Writes a snapshot as the text of a model file; the same snapshot always gives the same text.</summary>
    string Serialize(SchemaSnapshot snapshot);

    /// <summary>Reads the text of a model file; a text that is not a valid model, or of another format version, is a validation failure.</summary>
    Result<SchemaSnapshot> Deserialize(string text);
}
