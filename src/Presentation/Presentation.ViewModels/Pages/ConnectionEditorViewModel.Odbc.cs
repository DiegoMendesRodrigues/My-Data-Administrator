using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Fields of a connector whose address is one of the sources registered on the computer (ODBC, ADR-MDA-090).</summary>
public sealed partial class ConnectionEditorViewModel
{
    private const string DialectOption = "sql_dialect";

    /// <summary>The source picked from the list; picking one writes it as the address.</summary>
    [ObservableProperty]
    private string? _selectedSource;

    /// <summary>The dialect of the server behind the driver.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedDialect;

    /// <summary>Sources registered on this computer.</summary>
    public IReadOnlyList<string> Sources =>
        _connectors.FirstOrDefault(c => c.Id == SelectedConnector?.Value)?.Sources ?? [];

    /// <summary>Whether the address is one of the sources of the computer.</summary>
    public bool ShowSources => _connectors.FirstOrDefault(c => c.Id == SelectedConnector?.Value)?.Sources is not null;

    /// <summary>Whether the dialect is chosen in the form.</summary>
    public bool ShowDialect => OptionKeys.Contains(DialectOption);

    /// <summary>Dialects offered.</summary>
    public IReadOnlyList<ChoiceItem> Dialects { get; } =
    [
        new(SqlDialectIds.Ansi, "ANSI SQL"),
        new(SqlDialectIds.TSql, "Transact-SQL"),
        new(SqlDialectIds.PgSql, "PostgreSQL"),
        new(SqlDialectIds.MySql, "MySQL"),
        new(SqlDialectIds.MariaDb, "MariaDB"),
        new(SqlDialectIds.Sqlite, "SQLite"),
        new(SqlDialectIds.Oracle, "Oracle"),
        new(SqlDialectIds.Firebird, "Firebird"),
        new(SqlDialectIds.Db2, "IBM Db2"),
    ];

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Label.</summary>
    public string SourcesText => Strings.EditorSources;

    /// <summary>Label.</summary>
    public string SourcesHint => Strings.EditorSourcesHint;

    /// <summary>Label.</summary>
    public string DialectText => Strings.EditorDialect;
#pragma warning restore CA1822

    partial void OnSelectedSourceChanged(string? value)
    {
        if (value is not null)
        {
            Endpoint = value;
        }
    }

    private void ResetSources()
    {
        SelectedSource = null;
        SelectedDialect = ShowDialect ? Dialects[0] : null;
        OnPropertyChanged(nameof(Sources));
        OnPropertyChanged(nameof(ShowSources));
        OnPropertyChanged(nameof(ShowDialect));
    }

    private void LoadDialect(string? value) =>
        SelectedDialect = ShowDialect ? Dialects.FirstOrDefault(d => d.Value == value) ?? Dialects[0] : null;

    private void AddDialectOption(Dictionary<string, string> options)
    {
        if (ShowDialect && SelectedDialect is { } dialect)
        {
            options[DialectOption] = dialect.Value;
        }
    }
}
