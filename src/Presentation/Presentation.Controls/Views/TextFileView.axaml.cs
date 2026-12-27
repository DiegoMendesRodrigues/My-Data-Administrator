using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>A file of a project edited without a connection.</summary>
public sealed partial class TextFileView : UserControl
{
    /// <summary>Creates the view.</summary>
    public TextFileView() => AvaloniaXamlLoader.Load(this);
}
