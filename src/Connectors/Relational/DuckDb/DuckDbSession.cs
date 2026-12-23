using System.Data.Common;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>Session over a DuckDB connection, whose driver calls block.</summary>
internal sealed class DuckDbSession(DbConnection connection, SessionDescriptor descriptor, DuckDbProvider provider, bool readOnly)
    : AdoNetSession(connection, descriptor, provider, readOnly)
{
    /// <summary>Whether this is a DuckDB server (ADR-MDA-065) and not a file of this computer.</summary>
    public bool IsServer => Connection is DuckDbServerConnection;

    protected override bool BlockingDriver => true;
}
