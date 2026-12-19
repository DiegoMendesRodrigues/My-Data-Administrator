namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>An option of a combo box: stored value and localized label.</summary>
/// <param name="Value">Value sent to the application layer.</param>
/// <param name="Label">Text shown to the user.</param>
public sealed record ChoiceItem(string Value, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}
