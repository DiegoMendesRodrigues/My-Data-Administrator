using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>Creating database files (ADR-MDA-092) on the real host and disk.</summary>
public sealed partial class DesktopCompositionTests
{
    private Task<Result<Unit>> CreateDatabaseAsync(string connector, string path) =>
        RunAsync<ICreateLocalDatabaseUseCase, Result<Unit>>(u => u.ExecuteAsync(connector, path, Ct));

    [Theory]
    [InlineData("sqlite", "novo.db")]
    [InlineData("duckdb", "novo.duckdb")]
    public async Task NewDatabase_IsCreatedOnce_AndNeverOverwrites(string connector, string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_directory, "bancos-" + connector)).FullName;
        var path = Path.Combine(folder, name);

        var created = await CreateDatabaseAsync(connector, path);

        Assert.True(created.IsSuccess, created.Error?.Message);
        var bytes = await File.ReadAllBytesAsync(path, Ct);
        Assert.NotEmpty(bytes);
        Assert.Equal([path], Directory.GetFiles(folder));

        var again = await CreateDatabaseAsync(connector, path);

        Assert.Equal("database.file_exists", again.Error!.Code);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task NewDatabase_ThatCannotBeWritten_LeavesNothing()
    {
        var path = Path.Combine(_directory, "nao-existe", "novo.db");

        var created = await CreateDatabaseAsync("sqlite", path);

        Assert.False(created.IsSuccess);
        Assert.False(File.Exists(path));
        Assert.Equal("database.path_invalid", (await CreateDatabaseAsync("sqlite", "relativo.db")).Error!.Code);
        Assert.False((await CreateDatabaseAsync("postgresql", path)).IsSuccess);
    }
}
