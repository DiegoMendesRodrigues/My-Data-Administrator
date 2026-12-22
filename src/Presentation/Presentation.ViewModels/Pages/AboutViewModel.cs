using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

#pragma warning disable CA1822 // Bound from XAML.

/// <summary>What the About window shows: name, version, developer, license and links.</summary>
public sealed class AboutViewModel(AppInfo appInfo)
{
    /// <summary>Profile of the developer.</summary>
    public Uri LinkedInUri { get; } = new("https://www.linkedin.com/in/diegomendesrodrigues/");

    /// <summary>Source repository.</summary>
    public Uri GitHubUri { get; } = new("https://github.com/DiegoMendesRodrigues/My-Data-Administrator");

    /// <summary>Text of the license.</summary>
    public Uri LicenseUri { get; } = new("https://github.com/DiegoMendesRodrigues/My-Data-Administrator/blob/main/LICENSE");

    /// <summary>Website in the language of the interface; each translation says its own code.</summary>
    public Uri WebsiteUri => new("https://mydataadministrator.aplicativoia.online/?lang=" + Strings.WebsiteLanguage);

    /// <summary>Window title.</summary>
    public string Title => Strings.AboutWindowTitle;

    /// <summary>Product name.</summary>
    public string ProductName => Strings.AppTitle;

    /// <summary>Formatted version.</summary>
    public string Version => Strings.Format(Strings.AboutVersion, appInfo.Version);

    /// <summary>Who develops the application.</summary>
    public string Developer => Strings.AboutDeveloper;

    /// <summary>Short description.</summary>
    public string Description => Strings.AboutDescription;

    /// <summary>License notice.</summary>
    public string License => Strings.AboutLicense;

    /// <summary>Where local data is kept.</summary>
    public string DataFolder => Strings.Format(Strings.AboutDataFolder, appInfo.DataDirectory);

}
