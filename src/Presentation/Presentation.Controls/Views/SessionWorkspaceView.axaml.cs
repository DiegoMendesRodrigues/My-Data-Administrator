using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using MyDataAdministrator.Presentation.Controls.Editor;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Workspace of an open session.</summary>
public partial class SessionWorkspaceView : UserControl
{
    private const double MinResultHeight = 220;
    private GridLength _resultHeight = new(1, GridUnitType.Star);

    /// <summary>Creates the view.</summary>
    public SessionWorkspaceView()
    {
        InitializeComponent();
        ShowResultArea();
        ResultTabs.PropertyChanged += (_, e) =>
        {
            if (e.Property == ItemsControl.ItemCountProperty)
            {
                ShowResultArea();
            }
        };
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is SessionWorkspaceViewModel workspace)
        {
            workspace.AskValues = async values =>
                TopLevel.GetTopLevel(this) is Window owner && await new ScriptValuesWindow { DataContext = values }.ShowDialog<bool>(owner);
        }
    }

    // Without results the editor takes the whole height; the height the user dragged comes back with the next result.
    private void ShowResultArea()
    {
        var row = EditorGrid.RowDefinitions[5];
        var show = ResultTabs.ItemCount > 0;
        if (!show && row.Height.Value > 0)
        {
            _resultHeight = row.Height;
        }

        row.Height = show ? _resultHeight : new GridLength(0);
        row.MinHeight = show ? MinResultHeight : 0;
        ResultSplitter.IsVisible = show;
        ResultTabs.IsVisible = show;
    }

    /// <summary>
    /// A chart or a map needs more than half of the workspace. The split is only changed while it is still the default one:
    /// a height the user dragged is kept, and the default comes back with the rows.
    /// </summary>
    public void MakeRoomForDrawing(bool drawing)
    {
        var row = EditorGrid.RowDefinitions[5];
        var usual = new GridLength(1, GridUnitType.Star);
        var wide = new GridLength(2, GridUnitType.Star);
        if (drawing && row.Height == usual)
        {
            row.Height = wide;
        }
        else if (!drawing && row.Height == wide)
        {
            row.Height = usual;
        }
    }

    /// <summary>
    /// Moves between the explorer, the editor and the results (F6 by default). It is the keyboard way out of the editor, where Tab
    /// inserts a tab character (RNF-MDA-009).
    /// </summary>
    public void MoveRegion(bool back, Control? explorer)
    {
        Control[] regions = explorer is null ? [SqlEditorHost, ResultTabs] : [explorer, SqlEditorHost, ResultTabs];
        var current = Array.FindIndex(regions, region => region.IsKeyboardFocusWithin);
        var step = back ? regions.Length - 1 : 1;

        // A region that cannot take focus (the results before the first execution) is skipped.
        for (var i = 1; i <= regions.Length; i++)
        {
            var index = current < 0 ? i - 1 : (current + (step * i)) % regions.Length;
            if (FocusRegion(regions[index]))
            {
                break;
            }
        }
    }

    private static bool FocusRegion(Control region)
    {
        // The editor focuses its text area (or the text box in simple mode); the others take focus themselves.
        InputElement target = region is SqlEditorHost host && host.FocusTarget is { } inner ? inner : region;
        if (Focus(target))
        {
            return true;
        }

        // A tab control is not focusable itself; its selected tab (or the first focusable part) is.
        var part = target.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(d => d.Focusable && d.IsEffectivelyVisible);
        return part is not null && Focus(part);
    }

    private static bool Focus(InputElement element) =>
        element.IsEffectivelyVisible && element.Focus(NavigationMethod.Directional) && element.IsKeyboardFocusWithin;
}
