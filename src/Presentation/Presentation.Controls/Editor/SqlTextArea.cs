using Avalonia.Automation.Peers;
using AvaloniaEdit.Editing;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>
/// The text area of the SQL editor. It is the element that gets keyboard focus, so it is the one that needs
/// the automation peer (the AvaloniaEdit package ships none).
/// </summary>
public sealed class SqlTextArea : TextArea
{
    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(TextArea);

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new SqlEditorAutomationPeer(this);
}
