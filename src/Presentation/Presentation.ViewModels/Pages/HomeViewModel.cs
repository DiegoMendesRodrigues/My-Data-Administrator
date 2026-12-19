using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Welcome page.</summary>
public sealed class HomeViewModel : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavHome;

    /// <summary>Main heading.</summary>
    public string Heading => Strings.HomeTitle;

    /// <summary>Short description of the product.</summary>
    public string Subtitle => Strings.HomeSubtitle;

    /// <summary>Where to start.</summary>
    public string Hint => Strings.HomeConnectionsHint;
}
