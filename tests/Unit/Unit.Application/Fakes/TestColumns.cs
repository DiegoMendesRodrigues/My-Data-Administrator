using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

/// <summary>Columns of the table <c>table/main/t</c>, as a connector lists them.</summary>
internal static class TestColumns
{
    public static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());
}
