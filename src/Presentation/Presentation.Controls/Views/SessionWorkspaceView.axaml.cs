using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using MyDataAdministrator.Presentation.Controls.Editor;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Workspace of an open session.</summary>
public partial class SessionWorkspaceView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SessionWorkspaceView()
    {
        InitializeComponent();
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
