using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Manual;

/// <summary>A line of the table of contents.</summary>
/// <param name="Id">Section it opens.</param>
/// <param name="Title">Heading.</param>
/// <param name="Number">Number of the chapter, or <c>null</c> for a section.</param>
/// <param name="IsSection">Whether it is indented under a chapter.</param>
public sealed record ManualEntry(string Id, string Title, string? Number, bool IsSection)
{
    /// <summary>Whether the number badge is shown.</summary>
    public bool HasNumber => Number is not null;
}

/// <summary>An occurrence of the searched text.</summary>
/// <param name="Segment">Text where it is.</param>
/// <param name="Start">Position in that text.</param>
/// <param name="Length">Length in that text.</param>
public sealed record ManualHit(int Segment, int Start, int Length);

/// <summary>The user manual window: contents, the chapter being read and the search.</summary>
public sealed partial class UserManualViewModel : ObservableObject
{
    private readonly CompareInfo _compare;
    private readonly Dictionary<int, ManualChapter> _chapterOfSegment = [];
    private readonly Dictionary<string, ManualChapter> _chapterOfSection = new(StringComparer.Ordinal);
    private int _hit = -1;

    /// <summary>Creates the view model over a parsed manual, searching with the rules of its language.</summary>
    public UserManualViewModel(ManualDocument document, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(culture);
        Document = document;
        _compare = culture.CompareInfo;
        var entries = new List<ManualEntry>();
        foreach (var chapter in document.Chapters)
        {
            foreach (var section in chapter.Sections)
            {
                _chapterOfSection[section.Id] = chapter;
                foreach (var segment in section.Blocks.SelectMany(b => b.Segments))
                {
                    _chapterOfSegment[segment.Index] = chapter;
                }

                if (section.Level < 3)
                {
                    var number = section.Level == 1 && chapter.Number > 0 ? chapter.Number.ToString(CultureInfo.InvariantCulture) : null;
                    entries.Add(new ManualEntry(section.Id, section.Title, number, section.Level > 1));
                }
            }
        }

        Entries = entries;
        _chapter = document.Chapters[0];
        _selectedEntry = entries[0];
    }

    /// <summary>Raised when the reader must bring a section, or a text, into view.</summary>
    public event EventHandler<(string? Section, int? Segment)>? ScrollRequested;

    /// <summary>The manual.</summary>
    public ManualDocument Document { get; }

    /// <summary>The table of contents.</summary>
    public IReadOnlyList<ManualEntry> Entries { get; }

    /// <summary>The occurrences of the searched text, in reading order.</summary>
    public IReadOnlyList<ManualHit> Hits { get; private set; } = [];

    /// <summary>The occurrence being shown, or <c>null</c>.</summary>
    public ManualHit? CurrentHit => _hit < 0 ? null : Hits[_hit];

    /// <summary>The chapter shown on the right.</summary>
    [ObservableProperty]
    private ManualChapter _chapter;

    /// <summary>The line selected in the contents.</summary>
    [ObservableProperty]
    private ManualEntry? _selectedEntry;

    /// <summary>The text searched for.</summary>
    [ObservableProperty]
    private string _query = string.Empty;

    /// <summary>"3 of 12", or that nothing was found.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    /// <summary>Raised when the highlights changed and the chapter must be drawn again.</summary>
    public event EventHandler? HighlightsChanged;

    /// <summary>Opens a section, from the contents or from a link.</summary>
    public void Open(string section)
    {
        if (!_chapterOfSection.TryGetValue(section, out var chapter))
        {
            return;
        }

        Chapter = chapter;
        SelectedEntry = Entries.FirstOrDefault(e => e.Id == section) ?? SelectedEntry;
        ScrollRequested?.Invoke(this, (section, null));
    }

    partial void OnSelectedEntryChanged(ManualEntry? value)
    {
        if (value is not null && _chapterOfSection[value.Id] is var chapter)
        {
            Chapter = chapter;
            ScrollRequested?.Invoke(this, (value.Id, null));
        }
    }

    partial void OnQueryChanged(string value)
    {
        var hits = new List<ManualHit>();
        var query = value.Trim();
        if (query.Length >= 2)
        {
            const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            foreach (var segment in Document.Chapters.SelectMany(c => c.Sections).SelectMany(s => s.Blocks).SelectMany(b => b.Segments))
            {
                var at = 0;
                while (at < segment.Text.Length)
                {
                    var found = _compare.IndexOf(segment.Text.AsSpan(at), query, Options, out var length);
                    if (found < 0 || length == 0)
                    {
                        break;
                    }

                    hits.Add(new ManualHit(segment.Index, at + found, length));
                    at += found + length;
                }
            }
        }

        Hits = hits;
        _hit = -1;
        if (hits.Count > 0)
        {
            Move(1);
            return;
        }

        Status = query.Length >= 2 ? Strings.ManualNoMatches : string.Empty;
        HighlightsChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Next() => Move(1);

    [RelayCommand]
    private void Previous() => Move(-1);

    private void Move(int step)
    {
        if (Hits.Count == 0)
        {
            return;
        }

        _hit = _hit < 0 ? 0 : (_hit + step + Hits.Count) % Hits.Count;
        Status = string.Format(CultureInfo.CurrentCulture, Strings.ManualMatches, _hit + 1, Hits.Count);
        var hit = Hits[_hit];
        Chapter = _chapterOfSegment[hit.Segment];
        HighlightsChanged?.Invoke(this, EventArgs.Empty);
        ScrollRequested?.Invoke(this, (null, hit.Segment));
    }
}
