using Avalonia.Controls;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Asks for the values of the parameters and variables of a script.</summary>
public sealed partial class ScriptValuesWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ScriptValuesWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ScriptValuesViewModel values)
        {
            values.Closed += (_, run) => Close(run);
        }
    }
}
