using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Version, license and data folder.</summary>
public sealed class AboutViewModel(AppInfo appInfo) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavAbout;

    /// <summary>Product name.</summary>
    public string ProductName => Strings.AppTitle;

    /// <summary>Formatted version.</summary>
    public string Version => Strings.Format(Strings.AboutVersion, appInfo.Version);

    /// <summary>Short description.</summary>
    public string Description => Strings.AboutDescription;

    /// <summary>License notice.</summary>
    public string License => Strings.AboutLicense;

    /// <summary>Where local data is kept.</summary>
    public string DataFolder => Strings.Format(Strings.AboutDataFolder, appInfo.DataDirectory);
}
