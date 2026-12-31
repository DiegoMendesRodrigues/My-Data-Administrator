using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>
/// Arquivo, Preferências: theme, language, visible bars and data folder. The page edits a draft that only Salvar applies; the
/// switches of the Janela menu apply and are saved at once. Nothing here is sensitive.
/// </summary>
public sealed partial class PreferencesViewModel(IUseCaseRunner useCases, IDataLocationService location, IFileDialogService files, Snippets.SnippetLibrary? snippets = null, UpdatesViewModel? updates = null)
    : PageViewModel
{
    private readonly SemaphoreSlim _saving = new(1, 1);

    /// <summary>Raised when the window of the code templates should open.</summary>
    public event EventHandler? SnippetsRequested;

    /// <summary>A view model for the window of the code templates; <c>null</c> when there are none.</summary>
    public Snippets.SnippetsViewModel? CreateSnippets() => snippets is null ? null : new Snippets.SnippetsViewModel(snippets);

    [RelayCommand]
    private void OpenSnippets() => SnippetsRequested?.Invoke(this, EventArgs.Empty);
    private string _language = AppearanceSettingsDto.LanguageSystem;
    private bool _loading;

    /// <inheritdoc />
    public override string Title => Strings.NavPreferences;

    /// <summary>Heading of the appearance section.</summary>
    public string AppearanceText => Strings.PrefAppearance;

    /// <summary>Label of the theme choice.</summary>
    public string ThemeText => Strings.PrefTheme;

    /// <summary>Label of the language choice.</summary>
    public string LanguageText => Strings.PrefLanguage;

    /// <summary>Heading of the visibility switches.</summary>
    public string VisibleText => Strings.PrefVisible;

    /// <summary>Label of the data folder.</summary>
    public string DataFolderText => Strings.PrefDataFolder;

    /// <summary>What changing the data folder does, or why it cannot be changed.</summary>
    public string DataFolderHint => location.IsOverridden ? Strings.PrefDataFolderOverridden : Strings.PrefDataFolderHint;

    /// <summary>Whether the folder can be changed here.</summary>
    public bool CanChangeDataFolder => !location.IsOverridden;

    /// <summary>Text of the button that picks a folder.</summary>
    public string BrowseText => Strings.PrefBrowse;

    /// <summary>Text of the save button.</summary>
    public string SaveText => Strings.PrefSave;

    /// <summary>Text of the cancel button.</summary>
    public string CancelText => Strings.PrefCancel;

    /// <summary>Label of the navigation panel switch.</summary>
    public string NavigatorText => Strings.MenuShowNavigator;

    /// <summary>Label of the toolbars switch.</summary>
    public string ToolbarText => Strings.MenuShowToolbar;

    /// <summary>Label of the status bar switch.</summary>
    public string StatusBarText => Strings.MenuShowStatusBar;

    /// <summary>The themes the user can pick.</summary>
    public ObservableCollection<ChoiceItem> Themes { get; } =
    [
        new(AppearanceSettingsDto.ThemeSystem, Strings.PrefThemeSystem),
        new(AppearanceSettingsDto.ThemeLight, Strings.PrefThemeLight),
        new(AppearanceSettingsDto.ThemeDark, Strings.PrefThemeDark),
    ];

    /// <summary>The languages the user can pick.</summary>
    public ObservableCollection<ChoiceItem> Languages { get; } =
    [
        new(AppearanceSettingsDto.LanguageSystem, Strings.PrefLanguageSystem),
        new(AppearanceSettingsDto.LanguagePortuguese, Strings.PrefLanguagePortuguese),
        new(AppearanceSettingsDto.LanguagePortuguesePortugal, Strings.PrefLanguagePortuguesePortugal),
        new(AppearanceSettingsDto.LanguageEnglish, Strings.PrefLanguageEnglish),
        new(AppearanceSettingsDto.LanguageSpanish, Strings.PrefLanguageSpanish),
        new(AppearanceSettingsDto.LanguageGerman, Strings.PrefLanguageGerman),
        new(AppearanceSettingsDto.LanguageFrench, Strings.PrefLanguageFrench),
    ];

    /// <summary>The theme in use (<c>system</c>, <c>light</c> or <c>dark</c>).</summary>
    [ObservableProperty]
    private string _themeValue = AppearanceSettingsDto.ThemeSystem;

    /// <summary>Whether the navigation panel is shown.</summary>
    [ObservableProperty]
    private bool _showNavigator = true;

    /// <summary>Whether the toolbars are shown.</summary>
    [ObservableProperty]
    private bool _showToolbar = true;

    /// <summary>Whether the window status bar is shown.</summary>
    [ObservableProperty]
    private bool _showStatusBar = true;

    /// <summary>The theme picked on the page.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedTheme;

    /// <summary>The language picked on the page.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedLanguage;

    /// <summary>The navigation panel switch of the page.</summary>
    [ObservableProperty]
    private bool _draftShowNavigator = true;

    /// <summary>The toolbars switch of the page.</summary>
    [ObservableProperty]
    private bool _draftShowToolbar = true;

    /// <summary>The status bar switch of the page.</summary>
    [ObservableProperty]
    private bool _draftShowStatusBar = true;

    /// <summary>Label of the automatic check of new versions.</summary>
    public string CheckUpdatesText => Strings.PrefCheckUpdates;

    /// <summary>Whether there is an update check to configure.</summary>
    public bool CanCheckUpdates => updates is not null;

    private bool _checkUpdates;

    /// <summary>The update check switch of the page.</summary>
    [ObservableProperty]
    private bool _draftCheckUpdates;

    /// <summary>The data folder typed or picked on the page.</summary>
    [ObservableProperty]
    private string _dataFolder = location.ConfiguredFolder;

    /// <summary>The result of the last save.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>The message of the last failed save, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    /// <summary>Whether there is a result to show.</summary>
    public bool HasStatus => Status is not null;

    /// <summary>Whether the last save failed.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Reads the saved settings (the defaults when there are none).</summary>
    public async Task LoadAsync()
    {
        var loaded = await useCases.RunAsync<IAppearanceUseCases, Result<AppearanceSettingsDto>>(
            uc => uc.GetAsync(CancellationToken.None));
        Apply(loaded.IsSuccess ? loaded.Value : AppearanceSettingsDto.Default);
        _checkUpdates = updates is not null && await updates.IsAutomaticAsync();
        Cancel();
        await LoadHostKeysAsync();
    }

    /// <summary>The window showing the preferences is done: the user cancelled or saved with nothing left to read.</summary>
    public event EventHandler? Closing;

    [RelayCommand]
    private void Dismiss() => Closing?.Invoke(this, EventArgs.Empty);

    /// <summary>Throws away what was changed on the page.</summary>
    [RelayCommand]
    private void Cancel()
    {
        SelectedTheme = Themes.First(t => t.Value == ThemeValue);
        SelectedLanguage = Languages.First(l => l.Value == _language);
        DraftShowNavigator = ShowNavigator;
        DraftShowToolbar = ShowToolbar;
        DraftShowStatusBar = ShowStatusBar;
        DraftCheckUpdates = _checkUpdates;
        DataFolder = location.ConfiguredFolder;
        ErrorMessage = null;
        Status = null;
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await files.PickFolderAsync() is { } folder)
        {
            DataFolder = folder;
        }
    }

    /// <summary>Applies and saves what the page shows. The data folder is checked first, so an invalid one saves nothing.</summary>
    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task SaveAsync()
    {
        ErrorMessage = null;
        Status = null;
        var settings = new AppearanceSettingsDto(
            SelectedTheme?.Value ?? ThemeValue, DraftShowNavigator, DraftShowToolbar, DraftShowStatusBar,
            SelectedLanguage?.Value ?? _language);
        var restart = settings.Language != _language;
        var hasDatabase = false;
        var folder = DataFolder.Trim();
        if (!location.IsOverridden && folder != location.ConfiguredFolder)
        {
            var changed = location.Change(folder);
            if (changed.Problem != DataFolderProblem.None)
            {
                ErrorMessage = changed.Problem switch
                {
                    DataFolderProblem.NotAbsolute => Strings.PrefFolderNotAbsolute,
                    DataFolderProblem.InsideCurrent => Strings.PrefFolderInside,
                    _ => Strings.PrefFolderNotWritable,
                };
                return;
            }

            restart = true;
            hasDatabase = changed.HasDatabase;
            DataFolder = location.ConfiguredFolder;
        }

        Apply(settings);
        if (!await PersistAsync())
        {
            return;
        }

        if (updates is not null && DraftCheckUpdates != _checkUpdates)
        {
            _checkUpdates = DraftCheckUpdates;
            await updates.SetAutomaticAsync(_checkUpdates);
        }

        var done = restart ? Strings.PrefRestart : Strings.PrefSaved;
        Status = hasDatabase ? done + " " + Strings.PrefFolderHasDatabase : done;
        UserNotices.Post(false, Status);
        if (!restart)
        {
            Closing?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Apply(AppearanceSettingsDto settings)
    {
        _loading = true;
        try
        {
            _language = settings.Language;
            ThemeValue = settings.Theme;
            ShowNavigator = settings.ShowNavigator;
            ShowToolbar = settings.ShowToolbar;
            ShowStatusBar = settings.ShowStatusBar;
        }
        finally
        {
            _loading = false;
        }
    }

    // A switch of the Janela menu: the page follows it and it is saved at once.
    partial void OnShowNavigatorChanged(bool value) => Toggled(() => DraftShowNavigator = value);

    partial void OnShowToolbarChanged(bool value) => Toggled(() => DraftShowToolbar = value);

    partial void OnShowStatusBarChanged(bool value) => Toggled(() => DraftShowStatusBar = value);

    private void Toggled(Action follow)
    {
        if (!_loading)
        {
            follow();
            _ = PersistAsync();
        }
    }

    private async Task<bool> PersistAsync()
    {
        // One save at a time, each with the settings of its turn: the last one written is what the window shows.
        await _saving.WaitAsync();
        try
        {
            var settings = new AppearanceSettingsDto(ThemeValue, ShowNavigator, ShowToolbar, ShowStatusBar, _language);
            var saved = await useCases.RunAsync<IAppearanceUseCases, Result<Unit>>(
                uc => uc.SaveAsync(settings, CancellationToken.None));
            ErrorMessage = saved.IsSuccess ? null : Strings.PrefSaveFailed;
            return saved.IsSuccess;
        }
        finally
        {
            _saving.Release();
        }
    }
}
