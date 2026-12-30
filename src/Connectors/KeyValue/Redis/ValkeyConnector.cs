namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Valkey connector (ADR-MDA-029): Valkey speaks the Redis protocol, so it reuses the Redis connector under its own ID,
/// with its own manifest, SQL dialect and documentation. Reads and writes as Redis does (ADR-MDA-098).
/// </summary>
public sealed class ValkeyConnector : RedisConnector
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string ValkeyId = "valkey";

    /// <summary>Creates the connector.</summary>
    public ValkeyConnector(TimeProvider timeProvider)
        : base(ValkeyId, "Valkey", timeProvider)
    {
    }
}
