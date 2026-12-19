using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>Used only by <c>dotnet ef</c> to create migrations.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MdaDbContext>
{
    public MdaDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MdaDbContext>()
            .UseSqlite(new LocalStorageOptions(Path.Combine(Path.GetTempPath(), "mda-design.db")).ConnectionString)
            .Options);
}
