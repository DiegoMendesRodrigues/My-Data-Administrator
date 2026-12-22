namespace MyDataAdministrator.Application.Contracts.Appearance;

/// <summary>How the window looks (Arquivo, Preferências): the theme and which bars are shown.</summary>
/// <param name="Theme"><c>system</c> (follows the operating system), <c>light</c> or <c>dark</c>.</param>
/// <param name="ShowNavigator">Whether the navigation panel is shown.</param>
/// <param name="ShowToolbar">Whether the main toolbar and the context bar are shown.</param>
/// <param name="ShowStatusBar">Whether the window status bar is shown.</param>
public sealed record AppearanceSettingsDto(string Theme, bool ShowNavigator, bool ShowToolbar, bool ShowStatusBar)
{
    /// <summary>Theme that follows the operating system.</summary>
    public const string ThemeSystem = "system";

    /// <summary>Light theme.</summary>
    public const string ThemeLight = "light";

    /// <summary>Dark theme.</summary>
    public const string ThemeDark = "dark";

    /// <summary>The defaults: follow the system, everything visible.</summary>
    public static AppearanceSettingsDto Default { get; } = new(ThemeSystem, true, true, true);

    /// <summary>Whether the theme is one of the three known values.</summary>
    public bool IsValid => Theme is ThemeSystem or ThemeLight or ThemeDark;
}
