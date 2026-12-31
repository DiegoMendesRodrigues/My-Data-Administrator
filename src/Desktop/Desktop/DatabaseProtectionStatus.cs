using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Desktop;

/// <summary>Tells the window whether the local database could be encrypted (ADR-MDA-053).</summary>
internal sealed class DatabaseProtectionStatus(LocalDatabaseKey key) : IDatabaseProtectionStatus
{
    public bool IsUnprotected => key.IsUnprotected;
}
