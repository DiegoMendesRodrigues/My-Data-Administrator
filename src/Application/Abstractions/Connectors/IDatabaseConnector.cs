namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// An official connector. Implementations wrap one driver and never expose driver types outside
/// the connector assembly (DADS §9.1).
/// </summary>
public interface IDatabaseConnector
{
    /// <summary>Static description.</summary>
    ConnectorDescriptor Descriptor { get; }

    /// <summary>Opens and tests connections.</summary>
    IConnectionFactory ConnectionFactory { get; }

    /// <summary>Reads metadata.</summary>
    IMetadataProvider MetadataProvider { get; }

    /// <summary>Executes commands.</summary>
    IQueryExecutor QueryExecutor { get; }

    /// <summary>Builds paged reads of tables and views.</summary>
    IDataBrowseProvider DataBrowser { get; }

    /// <summary>Declares capabilities.</summary>
    ICapabilityProvider CapabilityProvider { get; }

    /// <summary>Maps provider types.</summary>
    ITypeMapper TypeMapper { get; }
}
