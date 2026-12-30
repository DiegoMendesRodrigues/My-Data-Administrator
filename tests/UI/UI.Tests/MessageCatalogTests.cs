using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.UI.Tests.Localization;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The English texts of the inner layers are translated when shown (ADR-MDA-107, RNF-MDA-015).</summary>
public sealed class MessageCatalogTests
{
    private static readonly string[] Languages = [string.Empty, "pt-PT", "es", "de", "fr"];

    private static readonly ResourceManager Catalog = new("MyDataAdministrator.Presentation.Resources.Messages", typeof(Messages).Assembly);

    [Fact]
    public void Catalog_HasExactlyTheTextsOfTheSources_InEveryLanguage_WithTheSameHoles()
    {
        var texts = SourceTextScanner.Scan(Path.Combine(Repository(), "src"));
        Assert.True(texts.Count > 1000, "The sources were not read.");
        foreach (var language in Languages)
        {
            var set = Catalog.GetResourceSet(
                language.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language), createIfNotExists: true, tryParents: false)!;
            var catalog = set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!, StringComparer.Ordinal);

            // A changed English text fails both ways: it is missing, and the old key is left over.
            Assert.Equal([], texts.Where(t => !catalog.ContainsKey(t)).Take(20));
            Assert.Equal([], catalog.Keys.Where(k => !texts.Contains(k)).Take(20));
            foreach (var (key, value) in catalog)
            {
                Assert.False(string.IsNullOrWhiteSpace(value), $"{language}: {key}");
                Assert.Equal(Holes(key), Holes(value));
            }
        }
    }

    [Theory]
    [InlineData("AI is turned off.", "pt-BR", "AI is turned off.")]
    [InlineData("Program not found: pg_dump", "de", "Programm nicht gefunden: pg_dump")]
    [InlineData("The session is read-only: a row with this key already exists.", "de", "Die Sitzung ist schreibgeschützt: eine Zeile mit diesem Schlüssel ist bereits vorhanden.")]
    [InlineData("ERROR: relation \"x\" does not exist", "fr", "ERROR: relation \"x\" does not exist")]
    public void Translate_UsesTheInterfaceLanguage_AndKeepsWhatIsNotOurs(string text, string culture, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var translated = Messages.Translate(text);
            if (text == "AI is turned off.")
            {
                Assert.NotEqual(text, translated);
            }
            else
            {
                Assert.Equal(expected, translated);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void Translate_KeepsEnglishForAnEnglishInterface()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            Assert.Equal("AI is turned off.", Messages.Translate("AI is turned off."));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void ViewModels_DoNotShowAnErrorMessageWithoutTranslatingIt()
    {
        // ErrorTexts.Describe, and what hands the message to it, translate on their own.
        var raw = new Regex(@"(?<!Messages\.Translate\()\b[\w.]+!?\.Error[!?]?\.Message\b");
        var handed = new Regex(@"(Describe|Localize|SaveError|ReopenFailed)\([^()]*,\s*$");
        var folder = Path.Combine(Repository(), "src", "Presentation", "Presentation.ViewModels");
        var found = new List<string>();
        foreach (var path in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            var code = File.ReadAllText(path);
            found.AddRange(raw.Matches(code)
                .Where(m => !handed.IsMatch(code[Math.Max(0, m.Index - 120)..m.Index]))
                .Select(m => $"{Path.GetFileName(path)}: {m.Value}"));
        }

        Assert.Equal([], found);
    }

    private static List<string> Holes(string text) => [.. Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order(StringComparer.Ordinal)];

    private static string Repository()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "MyDataAdministrator.sln")))
        {
            folder = Path.GetDirectoryName(folder) ?? throw new InvalidOperationException("The repository was not found.");
        }

        return folder;
    }
}
