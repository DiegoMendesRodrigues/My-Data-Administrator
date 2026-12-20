using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>
/// Minimal automation peer of the SQL editor: role, name and value, which is the same as Avalonia's own
/// <c>TextBox</c> offers (RNF-MDA-009). Line, character and selection reading need a text provider that
/// Avalonia 12.2.2 does not have (see docs/plano/Fase-3-gate-acessibilidade.md; Avalonia issues #22168
/// and #22178), so they are pending the decision recorded for Sprint 15.
/// </summary>
public sealed class SqlEditorAutomationPeer : ControlAutomationPeer, IValueProvider
{
    /// <summary>Creates the peer.</summary>
    public SqlEditorAutomationPeer(SqlTextArea owner)
        : base(owner)
    {
    }

    /// <summary>The text area.</summary>
    public new SqlTextArea Owner => (SqlTextArea)base.Owner;

    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc />
    public string? Value => Owner.Document?.Text ?? string.Empty;

    /// <inheritdoc />
    public void SetValue(string? value)
    {
        if (Owner.Document is { } document)
        {
            document.Replace(0, document.TextLength, value ?? string.Empty);
        }
    }

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;
}
