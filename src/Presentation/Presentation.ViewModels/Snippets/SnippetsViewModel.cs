using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels.Snippets;

/// <summary>A line of the list of templates.</summary>
/// <param name="Source">The template of the user, or <c>null</c> for a built-in one.</param>
/// <param name="Abbreviation">Abbreviation.</param>
/// <param name="Description">What it writes.</param>
/// <param name="Body">The command.</param>
/// <param name="Enabled">Whether the editor offers it.</param>
/// <param name="Origin">"Built-in", or the dialect of a template of the user.</param>
public sealed record SnippetRow(UserSnippet? Source, string Abbreviation, string Description, string Body, bool Enabled, string Origin)
{
    /// <summary>Whether it came with the application.</summary>
    public bool BuiltIn => Source is null;

    /// <summary>Dimmed when off.</summary>
    public double Opacity => Enabled ? 1 : 0.5;
}

/// <summary>
/// Creating, changing, duplicating, turning off, importing and exporting the code templates. Built-in templates are never
/// removed: they are turned off or copied.
/// </summary>
public sealed partial class SnippetsViewModel : ViewModelBase
{
    private readonly SnippetLibrary _library;
    private bool _filling;

    internal SnippetsViewModel(SnippetLibrary library)
    {
        _library = library;
        var dialects = library.Dialects.Dialects.Where(d => d.Id is not (SqlDialectIds.MongoDb or SqlDialectIds.Redis)).ToList();
        ViewDialects = [.. dialects.Select(d => new ChoiceItem(d.Id, d.DisplayName))];
        Dialects = [new ChoiceItem(string.Empty, Strings.SnippetAllDialects), .. ViewDialects];
        _viewDialect = ViewDialects.FirstOrDefault(d => d.Value == SqlDialectIds.Ansi) ?? ViewDialects[0];
        _dialect = Dialects[0];
    }

    /// <summary>The templates, those of the user first.</summary>
    public ObservableCollection<SnippetRow> Rows { get; } = [];

    /// <summary>Dialects whose built-in templates can be seen.</summary>
    public IReadOnlyList<ChoiceItem> ViewDialects { get; }

    /// <summary>Dialects a template of the user can belong to.</summary>
    public IReadOnlyList<ChoiceItem> Dialects { get; }

    /// <summary>The dialect of the built-in templates on the list.</summary>
    [ObservableProperty]
    private ChoiceItem _viewDialect;

    /// <summary>The selected line.</summary>
    [ObservableProperty]
    private SnippetRow? _selected;

    /// <summary>Abbreviation being edited.</summary>
    [ObservableProperty]
    private string _abbreviation = string.Empty;

    /// <summary>Description being edited.</summary>
    [ObservableProperty]
    private string _description = string.Empty;

    /// <summary>Command being edited.</summary>
    [ObservableProperty]
    private string _body = string.Empty;

    /// <summary>Dialect being edited.</summary>
    [ObservableProperty]
    private ChoiceItem _dialect;

    /// <summary>Whether the editor offers the template.</summary>
    [ObservableProperty]
    private bool _enabled = true;

    /// <summary>Result of the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether the fields can be changed: a new template or one of the user.</summary>
    public bool CanEdit => Selected is null or { BuiltIn: false };

    /// <summary>Whether the selected template can be removed.</summary>
    public bool CanDelete => Selected is { BuiltIn: false };

    /// <summary>Whether there is a template to copy.</summary>
    public bool CanDuplicate => Selected is not null;

    /// <summary>Reads the templates and fills the list.</summary>
    public async Task LoadAsync()
    {
        await _library.ReloadAsync();
        Fill(null);
    }

    partial void OnViewDialectChanged(ChoiceItem value) => Fill(Selected?.Abbreviation);

    partial void OnSelectedChanged(SnippetRow? value)
    {
        _filling = true;
        Abbreviation = value?.Abbreviation ?? string.Empty;
        Description = value?.Description ?? string.Empty;
        Body = value?.Body ?? string.Empty;
        Dialect = Dialects.FirstOrDefault(d => d.Value == (value?.Source?.Dialect ?? string.Empty)) ?? Dialects[0];
        Enabled = value?.Enabled ?? true;
        _filling = false;
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(CanDuplicate));
    }

    // A built-in template has nothing to save: turning it on or off takes effect at once.
    partial void OnEnabledChanged(bool value)
    {
        if (!_filling && Selected is { BuiltIn: true } row && row.Enabled != value)
        {
            _ = SetBuiltInAsync(row.Abbreviation, value);
        }
    }

    private async Task SetBuiltInAsync(string abbreviation, bool enabled)
    {
        var result = await _library.UseCases.RunAsync<ISqlSnippetUseCases, Result<Unit>>(
            uc => uc.SetBuiltInEnabledAsync(abbreviation, enabled, CancellationToken.None));
        if (result.IsFailure)
        {
            Fail(result.Error);
            return;
        }

        await _library.ReloadAsync();
        Fill(abbreviation);
    }

    private void Fill(string? select)
    {
        var settings = _library.Settings;
        Rows.Clear();
        foreach (var s in settings.Snippets)
        {
            var origin = Dialects.FirstOrDefault(d => d.Value == (s.Dialect ?? string.Empty))?.Label ?? s.Dialect ?? string.Empty;
            Rows.Add(new SnippetRow(s, s.Abbreviation, s.Description, s.Body, s.Enabled, origin));
        }

        foreach (var s in _library.Catalog.BuiltIn(ViewDialect.Value))
        {
            Rows.Add(new SnippetRow(null, s.Abbreviation, SnippetLibrary.DescriptionOf(s.Abbreviation), s.Body,
                !settings.DisabledBuiltIns.Contains(s.Abbreviation, StringComparer.Ordinal), Strings.SnippetBuiltIn));
        }

        Selected = Rows.FirstOrDefault(r => r.Abbreviation == select);
    }

    /// <summary>Starts an empty template.</summary>
    [RelayCommand]
    private void New()
    {
        Selected = null;
        OnSelectedChanged(null);
        Status = null;
    }

    /// <summary>Copies the selected template into a new one of the user; nothing is saved yet.</summary>
    [RelayCommand]
    private void Duplicate()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var (abbreviation, description, body) = (row.Abbreviation + "2", row.Description, row.Body);
        var dialect = row.BuiltIn ? Dialects.First(d => d.Value == ViewDialect.Value) : Dialect;
        New();
        (Abbreviation, Description, Body, Dialect) = (abbreviation, description, body, dialect);
    }

    /// <summary>Saves the template on screen.</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!CanEdit)
        {
            return;
        }

        var snippet = new UserSnippet(Selected?.Source?.Id ?? Guid.Empty, Abbreviation, Description, Body,
            Dialect.Value.Length == 0 ? null : Dialect.Value, Enabled);
        var result = await _library.UseCases.RunAsync<ISqlSnippetUseCases, Result<UserSnippet>>(uc => uc.SaveAsync(snippet, CancellationToken.None));
        if (result.IsFailure)
        {
            Fail(result.Error);
            return;
        }

        await _library.ReloadAsync();
        Fill(result.Value.Abbreviation);
        Report(Strings.SnippetSaved);
    }

    /// <summary>Removes the selected template of the user (the view asks first).</summary>
    public async Task DeleteAsync()
    {
        if (Selected?.Source is not { } snippet)
        {
            return;
        }

        var result = await _library.UseCases.RunAsync<ISqlSnippetUseCases, Result<Unit>>(uc => uc.DeleteAsync(snippet.Id, CancellationToken.None));
        if (result.IsFailure)
        {
            Fail(result.Error);
            return;
        }

        await _library.ReloadAsync();
        Fill(null);
        Report(Strings.SnippetDeleted);
    }

    /// <summary>Writes the templates of the user to a file.</summary>
    [RelayCommand]
    private async Task ExportAsync()
    {
        var content = await _library.UseCases.RunAsync<ISqlSnippetUseCases, Result<string>>(uc => uc.ExportAsync(CancellationToken.None));
        if (content.IsFailure)
        {
            Fail(content.Error);
            return;
        }

        try
        {
            if (await _library.Files.SaveSnippetFileAsync(content.Value))
            {
                Report(Strings.SnippetExported);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportError(Strings.SnippetFileFailed);
        }
    }

    /// <summary>Adds the templates of a file.</summary>
    [RelayCommand]
    private async Task ImportAsync()
    {
        string? content;
        try
        {
            content = await _library.Files.ReadSnippetFileAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportError(Strings.SnippetFileFailed);
            return;
        }

        if (content is null)
        {
            return;
        }

        var result = await _library.UseCases.RunAsync<ISqlSnippetUseCases, Result<SnippetImportResult>>(uc => uc.ImportAsync(content, CancellationToken.None));
        if (result.IsFailure)
        {
            Fail(result.Error);
            return;
        }

        await _library.ReloadAsync();
        Fill(null);
        Report(Strings.Format(Strings.SnippetImported, result.Value.Imported, result.Value.Skipped, result.Value.Invalid));
    }

    private void Report(string text)
    {
        StatusIsError = false;
        Status = text;
    }

    private void ReportError(string text)
    {
        StatusIsError = true;
        Status = text;
    }

    private void Fail(Error error) => ReportError(error.Code switch
    {
        "snippet.duplicate" => Strings.SnippetDuplicate,
        "snippet.abbreviation_invalid" => Strings.SnippetBadAbbreviation,
        "snippet.body_invalid" => Strings.SnippetBadBody,
        "snippet.credentials" => Strings.SnippetCredentials,
        "snippet.file_invalid" => Strings.SnippetBadFile,
        _ => Messages.Translate(error.Message),
    });
}
