using System.Globalization;

namespace MyDataAdministrator.Presentation.Resources;

/// <summary>The text of the user manual, embedded from <c>docs/manual</c> (ADR-MDA-106).</summary>
public static class ManualContent
{
    private const string Prefix = "manual/";

    /// <summary>The languages the manual is written in.</summary>
    public static IReadOnlyList<string> Languages { get; } = ["pt-BR", "pt-PT", "en", "es", "de", "fr"];

    /// <summary>The language of the manual for an interface culture, falling back the same way the interface texts do.</summary>
    public static string LanguageFor(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (Languages.Contains(culture.Name))
        {
            return culture.Name;
        }

        return culture.TwoLetterISOLanguageName switch
        {
            // Portuguese outside Brazil (pt-AO, pt-MZ) has pt-PT as its parent culture.
            "pt" when culture.Name is not ("pt" or "") => "pt-PT",
            "en" or "es" or "de" or "fr" => culture.TwoLetterISOLanguageName,
            _ => "pt-BR",
        };
    }

    /// <summary>The Markdown files of a language: name and text.</summary>
    public static IReadOnlyList<(string Name, string Text)> Read(string language)
    {
        var assembly = typeof(ManualContent).Assembly;
        var folder = Prefix + language + "/";
        var files = new List<(string, string)>();
        foreach (var resource in assembly.GetManifestResourceNames())
        {
            // The separator of the folder depends on the system that built the assembly.
            var path = resource.Replace('\\', '/');
            if (path.StartsWith(folder, StringComparison.Ordinal) && path.EndsWith(".md", StringComparison.Ordinal))
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
                files.Add((path[folder.Length..], reader.ReadToEnd()));
            }
        }

        return files;
    }
}
