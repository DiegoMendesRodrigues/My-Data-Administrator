using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.History;

/// <summary>One line of the SQL history.</summary>
public sealed partial class HistoryEntryViewModel : ViewModelBase
{
    private const int PreviewLength = 140;

    private readonly QueryHistoryViewModel _owner;

    internal HistoryEntryViewModel(QueryHistoryEntryDto entry, string connectionName, QueryHistoryViewModel owner)
    {
        Entry = entry;
        ConnectionName = connectionName;
        _owner = owner;
    }

    /// <summary>The entry.</summary>
    public QueryHistoryEntryDto Entry { get; }

    /// <summary>Name of the connection it ran on.</summary>
    public string ConnectionName { get; }

    /// <summary>When it ran, in local time.</summary>
    public string When => Entry.ExecutedAtUtc.ToLocalTime().ToString("g", Strings.Culture ?? System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>First line of the text, cut short.</summary>
    public string Preview
    {
        get
        {
            if (Entry.SqlText is not { } text)
            {
                return Strings.HistoryTextNotKept;
            }

            var line = text.TrimStart().Split('\n', 2)[0].TrimEnd('\r');
            return line.Length > PreviewLength ? line[..PreviewLength] + "…" : line;
        }
    }

    /// <summary>The outcome, localized.</summary>
    public string Outcome => OutcomeText.Of(Entry.Outcome);

    /// <summary>Whether the entry did not succeed.</summary>
    public bool IsProblem => Entry.Outcome != "Succeeded";

    /// <summary>The whole command, for the tooltip.</summary>
    public string FullText => Entry.SqlText ?? Strings.HistoryTextNotKept;

    /// <summary>How long it took.</summary>
    public string Duration => DurationText.Of(Entry.DurationMilliseconds);

    /// <summary>Statements, rows and error, under the command.</summary>
    public string Details
    {
        get
        {
            var parts = new List<string>();
            if (Entry.StatementCount > 1)
            {
                parts.Add(Strings.Format(Strings.HistoryStatements, Entry.StatementCount));
            }

            if (Entry.RowsAffected is { } rows)
            {
                parts.Add(Strings.Format(Strings.HistoryRows, rows));
            }

            if (Entry.ErrorCode is { Length: > 0 } code)
            {
                parts.Add(Strings.Format(Strings.AuditError, code));
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>Whether there is something to say under the command.</summary>
    public bool HasDetails => Details.Length > 0;

    /// <summary>Whether the text is available to open.</summary>
    public bool CanOpen => Entry.SqlText is not null;

    /// <summary>Adds the text to the editor of the connection, without running it.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Open() => _owner.OpenInEditor(this);

    /// <summary>Deletes the entry.</summary>
    [RelayCommand]
    private Task DeleteAsync() => _owner.DeleteAsync(this);
}
