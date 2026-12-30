using System.Globalization;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Manual;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The user manual (ADR-MDA-106): six languages with the same structure, covering every function.</summary>
public sealed class ManualTests
{
    private static ManualDocument Load(string language) => ManualParser.Parse(ManualContent.Read(language), id => "[" + id + "]");

    private static List<ManualSection> Sections(ManualDocument document) => [.. document.Chapters.SelectMany(c => c.Sections)];

    private static IEnumerable<ManualRun> Runs(ManualDocument document) =>
        Sections(document).SelectMany(s => s.Blocks).SelectMany(b => b.Segments).SelectMany(s => s.Runs);

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("pt-PT")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    public void Manual_HasTheSameStructureInEveryLanguage(string language)
    {
        var reference = Load("pt-BR");
        var document = Load(language);

        Assert.Equal(ManualContent.Read("pt-BR").Select(f => f.Name).Order(), ManualContent.Read(language).Select(f => f.Name).Order());
        Assert.Equal(Outline(reference), Outline(document));
        Assert.Equal(Shots(reference), Shots(document));

        static List<string> Outline(ManualDocument d) =>
            [.. Sections(d).Select(s => $"{s.Level} {s.Id} {string.Join(",", s.Covers)} {s.Blocks.Count(b => b.Kind == ManualBlockKind.Code)}")];

        static List<string> Shots(ManualDocument d) =>
            [.. Sections(d).SelectMany(s => s.Blocks).Where(b => b.Kind == ManualBlockKind.Image).Select(b => b.Shot!)];
    }

    [Fact]
    public void Manual_CoversEveryFunction_AndItsLinksResolve()
    {
        var document = Load("pt-BR");
        var ids = Sections(document).Select(s => s.Id).ToList();
        var covered = Sections(document).SelectMany(s => s.Covers).ToHashSet(StringComparer.Ordinal);
        var functions = ShortcutRegistry.All.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Empty(functions.Except(covered));
        Assert.Empty(covered.Except(functions));
        Assert.All(Runs(document).Where(r => r.Link is not null), r => Assert.Contains(r.Link, ids));

        // {key:id} of a function that does not exist would show the placeholder of this test.
        foreach (var segment in Sections(document).SelectMany(s => s.Blocks).SelectMany(b => b.Segments))
        {
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(segment.Text, @"\[([a-z][A-Za-z0-9]+)\]"))
            {
                Assert.Contains(match.Groups[1].Value, functions);
            }
        }
    }

    [Theory]
    [InlineData("<b>x</b>")]
    [InlineData("[site](https://example.com)")]
    [InlineData("| a | b |")]
    public void Parser_RefusesWhatIsOutsideTheSubset(string line) =>
        Assert.Throws<FormatException>(() => ManualParser.Parse([("01-x.md", "# X {#x}\n\n" + line)], id => id));

    [Fact]
    public void Search_IgnoresCaseAndAccents_AndWalksTheResultsInACircle()
    {
        var document = ManualParser.Parse(
            [("01-a.md", "# Conexões {#a}\n\nUma **conexão** nova."), ("02-b.md", "# Outro {#b}\n\nSem nada. CONEXAO aqui.")], id => id);
        var manual = new UserManualViewModel(document, CultureInfo.GetCultureInfo("pt-BR"));

        manual.Query = "conexao";

        Assert.Equal(2, manual.Hits.Count);
        Assert.Equal("a", manual.Chapter.Sections[0].Id);
        manual.NextCommand.Execute(null);
        Assert.Equal("b", manual.Chapter.Sections[0].Id);
        manual.NextCommand.Execute(null);
        Assert.Equal("a", manual.Chapter.Sections[0].Id);
        manual.Query = "zzz";
        Assert.Empty(manual.Hits);
        Assert.Null(manual.CurrentHit);
    }

    [Theory]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-AO", "pt-PT")]
    [InlineData("es-MX", "es")]
    [InlineData("it-IT", "pt-BR")]
    public void Language_FollowsTheInterface(string culture, string expected) =>
        Assert.Equal(expected, ManualContent.LanguageFor(CultureInfo.GetCultureInfo(culture)));
}
