using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;

namespace MyDataAdministrator.Presentation.Resources;

/// <summary>
/// Translates, only when it is shown, the English text written by the inner layers (ADR-MDA-107). The English text is the
/// key of the catalog (<c>Messages.resx</c>); <c>{0}</c> in a key matches what was interpolated. Logs and audit keep the
/// English text, and what a server or a driver says is not ours and comes back as it is.
/// </summary>
public static partial class Messages
{
    private static readonly ResourceManager Catalog = new("MyDataAdministrator.Presentation.Resources.Messages", typeof(Messages).Assembly);

    private static readonly Lazy<IReadOnlyList<(string Key, Regex Pattern, int[] Holes)>> Templates = new(Compile);

    /// <summary>The text in the interface language, or the same text when the catalog does not have it.</summary>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Translate(string? text) => Translate(text, CultureInfo.CurrentUICulture, depth: 0);

    private static string? Translate(string? text, CultureInfo culture, int depth)
    {
        if (string.IsNullOrEmpty(text) || culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        if (Catalog.GetString(text, culture) is { } exact)
        {
            return exact;
        }

        foreach (var (key, pattern, holes) in Templates.Value)
        {
            var match = pattern.Match(text);
            if (!match.Success || Catalog.GetString(key, culture) is not { } translated)
            {
                continue;
            }

            var values = new object[holes.Max() + 1];
            Array.Fill(values, string.Empty);
            for (var i = 0; i < holes.Length; i++)
            {
                var value = match.Groups[i + 1].Value;

                // A message often carries another one of ours inside it.
                values[holes[i]] = depth < 2 ? Translate(value, culture, depth + 1)! : value;
            }

            return string.Format(CultureInfo.InvariantCulture, translated, values);
        }

        return text;
    }

    private static List<(string, Regex, int[])> Compile()
    {
        var keys = new List<string>();
        foreach (DictionaryEntry entry in Catalog.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!)
        {
            var key = (string)entry.Key;
            if (Hole().IsMatch(key))
            {
                keys.Add(key);
            }
        }

        // The most specific first: the one with more fixed text.
        return [.. keys.OrderByDescending(k => Hole().Replace(k, string.Empty).Length).ThenBy(k => k, StringComparer.Ordinal).Select(k =>
        {
            var parts = Hole().Split(k);
            var pattern = new System.Text.StringBuilder("^");
            var holes = new List<int>();
            for (var i = 0; i < parts.Length; i++)
            {
                if (i % 2 == 0)
                {
                    pattern.Append(Regex.Escape(parts[i]));
                }
                else
                {
                    holes.Add(int.Parse(parts[i], CultureInfo.InvariantCulture));
                    pattern.Append("(.*?)");
                }
            }

            pattern.Append('$');
            return (k, new Regex(pattern.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)), holes.ToArray());
        })];
    }

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Hole();
}
