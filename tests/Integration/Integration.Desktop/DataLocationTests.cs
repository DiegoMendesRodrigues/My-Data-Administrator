using Microsoft.Data.Sqlite;
using MyDataAdministrator.Desktop;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.IntegrationTests.Desktop;

public sealed class DataLocationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mda-location-").FullName;

    private string Default => Path.Combine(_root, "default");

    private string Other => Path.Combine(_root, "other");

    [Fact]
    public void Change_CopiesTheDatabaseAtTheNextStartAndKeepsTheOriginal()
    {
        CreateDatabase(Default, "original");
        var location = new DataLocation(Default, Default, overridden: false);

        Assert.Equal(DataFolderProblem.None, location.Change(Other).Problem);
        Assert.False(File.Exists(Path.Combine(Other, "mda.db")));
        File.WriteAllText(Path.Combine(Other, "mda.db.copying"), "left by an interrupted copy");
        DataLocation.CopyPending(Default);

        Assert.Equal("original", ReadMarker(Other));
        Assert.Equal("original", ReadMarker(Default));
        Assert.Equal(new DataPointer(Other), DataLocation.Read(Default));
    }

    [Fact]
    public void Change_ToAFolderWithADatabaseKeepsThatDatabase()
    {
        CreateDatabase(Default, "original");
        CreateDatabase(Other, "there already");

        var result = new DataLocation(Default, Default, overridden: false).Change(Other);
        DataLocation.CopyPending(Default);

        Assert.True(result.HasDatabase);
        Assert.Equal("there already", ReadMarker(Other));
    }

    [Fact]
    public void Change_RefusesARelativeOrNestedFolderAndWritesNoPointer()
    {
        CreateDatabase(Default, "original");
        var location = new DataLocation(Default, Default, overridden: false);

        Assert.Equal(DataFolderProblem.NotAbsolute, location.Change("relative").Problem);
        Assert.Equal(DataFolderProblem.InsideCurrent, location.Change(Path.Combine(Default, "inner")).Problem);
        Assert.Null(DataLocation.Read(Default));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static void CreateDatabase(string folder, string marker)
    {
        Directory.CreateDirectory(folder);
        using var connection = Open(folder);
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE marker (value TEXT); INSERT INTO marker VALUES ($value);";
        command.Parameters.AddWithValue("$value", marker);
        command.ExecuteNonQuery();
    }

    private static string? ReadMarker(string folder)
    {
        using var connection = Open(folder);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM marker";
        return command.ExecuteScalar() as string;
    }

    private static SqliteConnection Open(string folder)
    {
        var connection = new SqliteConnection($"Data Source={Path.Combine(folder, "mda.db")};Pooling=False");
        connection.Open();
        return connection;
    }
}
