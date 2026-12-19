using System.Data.Common;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>Session over an embedded DuckDB connection, whose driver calls block.</summary>
internal sealed class DuckDbSession(DbConnection connection, SessionDescriptor descriptor, DuckDbProvider provider, bool readOnly)
    : AdoNetSession(connection, descriptor, provider, readOnly)
{
    protected override bool BlockingDriver => true;
}
