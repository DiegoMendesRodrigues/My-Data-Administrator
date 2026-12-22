using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>
/// Arquivo, Preferências: the theme (following the operating system by default) and which bars are visible. Changes apply at
/// once and are saved in the local preferences; nothing here is sensitive.
/// </summary>
public sealed partial class PreferencesViewModel(IUseCaseRunner useCases) : PageViewModel
{
    private bool _loading;

    /// <inheritdoc />
    public override string Title => Strings.NavPreferences;

    /// <summary>Heading of the appearance section.</summary>
    public string AppearanceText => Strings.PrefAppearance;

    /// <summary>Label of the theme choice.</summary>
    public string ThemeText => Strings.PrefTheme;

    /// <summary>Heading of the visibility switches.</summary>
    public string VisibleText => Strings.PrefVisible;

    /// <summary>Where the preferences are kept.</summary>
    public string NoteText => Strings.PrefNote;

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

    /// <summary>The theme picked.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedTheme;

    /// <summary>Whether the navigation panel is shown.</summary>
    [ObservableProperty]
    private bool _showNavigator = true;

    /// <summary>Whether the toolbars are shown.</summary>
    [ObservableProperty]
    private bool _showToolbar = true;

    /// <summary>Whether the window status bar is shown.</summary>
    [ObservableProperty]
    private bool _showStatusBar = true;

    /// <summary>The message of the last failed save, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    /// <summary>Whether the last save failed.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>The theme value (<c>system</c>, <c>light</c> or <c>dark</c>).</summary>
    public string ThemeValue => SelectedTheme?.Value ?? AppearanceSettingsDto.ThemeSystem;

    /// <summary>Reads the saved settings (the defaults when there are none).</summary>
    public async Task LoadAsync()
    {
        var loaded = await useCases.RunAsync<IAppearanceUseCases, MyDataAdministrator.BuildingBlocks.Result<AppearanceSettingsDto>>(
            uc => uc.GetAsync(CancellationToken.None));
        var settings = loaded.IsSuccess ? loaded.Value : AppearanceSettingsDto.Default;
        _loading = true;
        try
        {
            SelectedTheme = Themes.First(t => t.Value == settings.Theme);
            ShowNavigator = settings.ShowNavigator;
            ShowToolbar = settings.ShowToolbar;
            ShowStatusBar = settings.ShowStatusBar;
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnSelectedThemeChanged(ChoiceItem? value)
    {
        OnPropertyChanged(nameof(ThemeValue));
        _ = SaveAsync();
    }

    partial void OnShowNavigatorChanged(bool value) => _ = SaveAsync();

    partial void OnShowToolbarChanged(bool value) => _ = SaveAsync();

    partial void OnShowStatusBarChanged(bool value) => _ = SaveAsync();

    private readonly SemaphoreSlim _saving = new(1, 1);

    private async Task SaveAsync()
    {
        if (_loading)
        {
            return;
        }

        // One save at a time, each with the settings of its turn: the last one written is what the window shows.
        await _saving.WaitAsync();
        try
        {
            var settings = new AppearanceSettingsDto(ThemeValue, ShowNavigator, ShowToolbar, ShowStatusBar);
            var saved = await useCases.RunAsync<IAppearanceUseCases, MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.BuildingBlocks.Unit>>(
                uc => uc.SaveAsync(settings, CancellationToken.None));
            ErrorMessage = saved.IsSuccess ? null : Strings.PrefSaveFailed;
        }
        finally
        {
            _saving.Release();
        }
    }
}
