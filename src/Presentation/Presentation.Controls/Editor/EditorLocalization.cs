using System.Reflection;
using System.Resources;
using AvaloniaEdit;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>
/// Translates the AvaloniaEdit search panel (RNF-MDA-015). The package keeps its texts in an internal
/// resource manager with English and Chinese only, so the manager is replaced by ours, whose keys have the
/// same names (see <c>Strings.resx</c>). If a package update changes that internal field, the panel keeps
/// its English texts and a test fails, so the change is noticed.
/// </summary>
public static class EditorLocalization
{
    private static readonly object Gate = new();
    private static bool _applied;

    /// <summary>Whether the search panel texts come from the application resources.</summary>
    public static bool IsApplied => _applied;

    /// <summary>Replaces the search panel texts; safe to call more than once. Must run before the first panel is created.</summary>
    public static void Apply()
    {
        lock (Gate)
        {
            if (_applied)
            {
                return;
            }

            var field = typeof(SR).GetField("resourceMan", BindingFlags.NonPublic | BindingFlags.Static);
            if (field is null)
            {
                return;
            }

            field.SetValue(null, new ResourceManager("MyDataAdministrator.Presentation.Resources.Strings", typeof(Strings).Assembly));
            _applied = true;
        }
    }
}
