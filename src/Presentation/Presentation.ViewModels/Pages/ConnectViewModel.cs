using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>
/// Banco de Dados, Conectar: the saved connections as a list to connect to or manage. It shows the same profiles, filter and form as
/// the connections page, so there is one place that loads and changes them.
/// </summary>
public sealed class ConnectViewModel(ConnectionsViewModel connections) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavConnect;

    /// <summary>The saved profiles and what can be done with them.</summary>
    public ConnectionsViewModel Connections { get; } = connections;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => Connections.OnNavigatedToAsync();
}
