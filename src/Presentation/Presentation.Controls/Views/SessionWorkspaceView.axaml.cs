using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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

        // F6 (and Shift+F6) moves between the explorer, the editor and the results. It is the keyboard
        // way out of the editor, where Tab inserts a tab character (RNF-MDA-009).
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    private Control[] Regions => [ObjectTree, SqlEditorHost, ResultTabs];

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F6 || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return;
        }

        var regions = Regions;
        var current = Array.FindIndex(regions, region => region.IsKeyboardFocusWithin);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? regions.Length - 1 : 1;

        // A region that cannot take focus (the results before the first execution) is skipped.
        for (var i = 1; i <= regions.Length; i++)
        {
            var index = current < 0 ? i - 1 : (current + (step * i)) % regions.Length;
            if (FocusRegion(regions[index]))
            {
                break;
            }
        }

        e.Handled = true;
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
