using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>A script preview on the whole screen, with its warnings below; Esc or the button goes back.</summary>
public partial class ScriptWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ScriptWindow() => InitializeComponent();

    /// <summary>Creates the window for a script.</summary>
    /// <param name="title">Title of the preview.</param>
    /// <param name="script">The text of the script.</param>
    /// <param name="notes">Its warnings.</param>
    public static ScriptWindow Create(string title, string script, IReadOnlyCollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var window = new ScriptWindow { Title = title };
        window.ScriptHeading.Text = title;
        window.FullScriptBox.Text = script;
        AutomationProperties.SetName(window.FullScriptBox, title);
        window.FullScriptNotes.ItemsSource = notes.ToList();
        window.FullScriptNotes.IsVisible = notes.Count > 0;
        return window;
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
