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

    private static readonly Lazy<IReadOnlyList<Template>> Templates = new(ReadTemplates);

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

        foreach (var template in Templates.Value)
        {
            if (!template.MayMatch(text))
            {
                continue;
            }

            var match = template.Pattern.Match(text);
            if (!match.Success || Catalog.GetString(template.Key, culture) is not { } translated)
            {
                continue;
            }

            var holes = template.Holes;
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

    private static List<Template> ReadTemplates()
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
        return [.. keys.OrderByDescending(k => Hole().Replace(k, string.Empty).Length).ThenBy(k => k, StringComparer.Ordinal).Select(k => new Template(k))];
    }

    /// <summary>A key with something interpolated. Its expression is only built for a text that begins and ends like it.</summary>
    private sealed class Template
    {
        private readonly string[] _parts;
        private readonly Lazy<Regex> _pattern;

        public Template(string key)
        {
            Key = key;

            // The fixed texts are in the even places, the numbers of the holes in the odd ones.
            _parts = Hole().Split(key);
            Holes = [.. _parts.Where((_, i) => i % 2 == 1).Select(n => int.Parse(n, CultureInfo.InvariantCulture))];
            _pattern = new Lazy<Regex>(() => new Regex(
                "^" + string.Concat(_parts.Select((p, i) => i % 2 == 0 ? Regex.Escape(p) : "(.*?)")) + "$",
                RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
        }

        public string Key { get; }

        public int[] Holes { get; }

        public Regex Pattern => _pattern.Value;

        // "$" also accepts a line break after the end.
        public bool MayMatch(string text) =>
            text.StartsWith(_parts[0], StringComparison.Ordinal)
            && (text.EndsWith(_parts[^1], StringComparison.Ordinal)
                || (text.EndsWith('\n') && text.AsSpan(0, text.Length - 1).EndsWith(_parts[^1], StringComparison.Ordinal)));
    }

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Hole();
}
