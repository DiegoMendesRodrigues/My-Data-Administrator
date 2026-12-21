namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// FerretDB connector (ADR-MDA-029): FerretDB speaks the MongoDB protocol, so it reuses the MongoDB connector under its own ID,
/// with its own manifest, SQL dialect and documentation. Read-only, like MongoDB.
/// </summary>
public sealed class FerretDbConnector : MongoDbConnector
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string FerretId = "ferretdb";

    /// <summary>Creates the connector.</summary>
    public FerretDbConnector(TimeProvider timeProvider)
        : base(FerretId, "FerretDB", timeProvider)
    {
    }
}
