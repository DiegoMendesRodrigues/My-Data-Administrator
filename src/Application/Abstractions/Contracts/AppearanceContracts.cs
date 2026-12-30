namespace MyDataAdministrator.Application.Contracts.Appearance;

/// <summary>How the window looks (Arquivo, Preferências): the theme, which bars are shown and the language.</summary>
/// <param name="Theme"><c>system</c> (follows the operating system), <c>light</c> or <c>dark</c>.</param>
/// <param name="ShowNavigator">Whether the navigation panel is shown.</param>
/// <param name="ShowToolbar">Whether the main toolbar and the context bar are shown.</param>
/// <param name="ShowStatusBar">Whether the window status bar is shown.</param>
/// <param name="Language"><c>system</c>, <c>pt-BR</c>, <c>pt-PT</c>, <c>en</c>, <c>es</c>, <c>de</c> or <c>fr</c>; applied when the application starts.</param>
public sealed record AppearanceSettingsDto(
    string Theme, bool ShowNavigator, bool ShowToolbar, bool ShowStatusBar, string Language = AppearanceSettingsDto.LanguageSystem)
{
    /// <summary>Theme that follows the operating system.</summary>
    public const string ThemeSystem = "system";

    /// <summary>Light theme.</summary>
    public const string ThemeLight = "light";

    /// <summary>Dark theme.</summary>
    public const string ThemeDark = "dark";

    /// <summary>Language of the operating system.</summary>
    public const string LanguageSystem = "system";

    /// <summary>Brazilian Portuguese.</summary>
    public const string LanguagePortuguese = "pt-BR";

    /// <summary>English.</summary>
    public const string LanguageEnglish = "en";

    /// <summary>European Portuguese.</summary>
    public const string LanguagePortuguesePortugal = "pt-PT";

    /// <summary>Spanish.</summary>
    public const string LanguageSpanish = "es";

    /// <summary>German.</summary>
    public const string LanguageGerman = "de";

    /// <summary>French.</summary>
    public const string LanguageFrench = "fr";

    /// <summary>The defaults: follow the system, everything visible.</summary>
    public static AppearanceSettingsDto Default { get; } = new(ThemeSystem, true, true, true);

    /// <summary>Whether the theme and the language are known values.</summary>
    public bool IsValid => Theme is ThemeSystem or ThemeLight or ThemeDark
        && Language is LanguageSystem or LanguagePortuguese or LanguagePortuguesePortugal or LanguageEnglish
            or LanguageSpanish or LanguageGerman or LanguageFrench;
}
