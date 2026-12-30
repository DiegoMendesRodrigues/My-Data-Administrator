using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Engines.Sql;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// The statements and texts of the catalog folders of every connector, without a server (ADR-MDA-071): hostile names stay
/// inside one change, a password never reaches the preview, and every folder, action and field has a text in both languages.
/// </summary>
public sealed class CatalogStatementTests
{
    private const string Hostile = "a\"b'c];`d--";
    private const string Password = "s3cr'et-value";

    private static readonly ServiceProvider Sql = new ServiceCollection().AddMdaSql().BuildServiceProvider();

    private static IEnumerable<(IDatabaseConnector Connector, CatalogFolder Folder, CatalogAction Action)> Actions() =>
        from connector in CapabilityMatrixTests.Connectors
        where connector.Catalog is not null
        from folder in connector.Catalog!.Folders
        from action in folder.Actions
        select (connector, folder, action);

    private static CatalogItem Item() => CatalogItem.FromColumns(
    [
        ("name", Hostile), ("item_key", "7"), ("schema", Hostile), ("database", Hostile), ("owner", Hostile), ("table_name", Hostile),
    ]);

    private static Dictionary<string, string> Values(CatalogAction action) => action.Parameters.ToDictionary(
        p => p.Name,
        p => p.Type switch
        {
            CatalogParameterType.Choice => p.Choices![0],
            CatalogParameterType.Boolean => "true",
            CatalogParameterType.Integer => "5",
            CatalogParameterType.Secret => Password,
            CatalogParameterType.IdentifierList => "a.b, " + Hostile.Replace(".", string.Empty, StringComparison.Ordinal),
            _ when p.Pattern is { } pattern => new[] { Hostile.Replace(";", string.Empty, StringComparison.Ordinal), "MDADB" }
                .First(v => Regex.IsMatch(v, "^(?:" + pattern + ")$", RegexOptions.None, TimeSpan.FromSeconds(1))),
            _ => Hostile,
        });

    [Fact]
    public void EveryAction_WithHostileNames_IsOneChange_AndItsPreviewHidesThePassword()
    {
        var splitter = Sql.GetRequiredService<IStatementSplitter>();
        var classifier = Sql.GetRequiredService<IStatementClassifier>();
        var dialects = Sql.GetRequiredService<ISqlDialectRegistry>();
        var checkedActions = 0;
        var problems = new List<string>();

        foreach (var (connector, folder, action) in Actions())
        {
            var name = $"{connector.Descriptor.Id} {folder.Kind}.{action.Kind}";
            var built = connector.Catalog!.BuildAction(folder.Kind, action.Kind, action.OnItem ? Item() : null, Values(action));
            if (built.IsFailure)
            {
                problems.Add(name + ": " + built.Error!.Message);
                continue;
            }

            checkedActions++;
            var script = built.Value;
            var split = splitter.Split(dialects.Resolve(connector.Descriptor.Id).Id, script.Text);
            if (!split.IsComplete || split.Statements.Count != 1)
            {
                problems.Add($"{name}: {split.Statements.Count} statements: {script.Text}");
            }

            if (!action.CopyOnly && classifier.Classify(connector.Descriptor.Id, script.Text) == StatementIntent.Read)
            {
                problems.Add(name + " is classified as a read: " + script.Text);
            }

            if (script.DisplayText.Contains("s3cr", StringComparison.Ordinal))
            {
                problems.Add(name + " shows the password");
            }

            Assert.Equal(action.Destructive, script.Destructive);
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        Assert.True(checkedActions > 20);
    }

    [Fact]
    public void EveryRequiredField_LeftEmpty_IsRefused()
    {
        foreach (var (connector, folder, action) in Actions())
        {
            foreach (var parameter in action.Parameters.Where(p => p.Required))
            {
                var values = Values(action);
                values[parameter.Name] = string.Empty;

                var built = connector.Catalog!.BuildAction(folder.Kind, action.Kind, action.OnItem ? Item() : null, values);

                Assert.True(built.IsFailure, $"{connector.Descriptor.Id} {folder.Kind}.{action.Kind}.{parameter.Name}");
            }
        }
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en")]
    [InlineData("pt-PT")]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    public void EveryFolderActionAndField_HasAText(string language)
    {
        var keys = Enum.GetNames<CatalogFolderKind>().Select(k => "Folder_" + k)
            .Concat(Enum.GetNames<CatalogActionKind>().Select(k => "Action_" + k))
            .Concat(Actions().SelectMany(a => a.Action.Parameters).Select(p => "Field_" + p.Name))
            .Distinct()
            .ToList();
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo(language);

            var missing = keys.Where(k => Strings.Catalog(k, string.Empty).Length == 0).ToList();

            Assert.True(missing.Count == 0, string.Join(", ", missing));
        }
        finally
        {
            Strings.Culture = previous;
        }
    }
}
