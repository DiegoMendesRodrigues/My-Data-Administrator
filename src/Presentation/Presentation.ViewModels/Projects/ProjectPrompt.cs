using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDataAdministrator.Presentation.ViewModels.Projects;

/// <summary>A choice of a prompt.</summary>
/// <param name="Label">Text shown.</param>
/// <param name="Value">What the choice stands for.</param>
public sealed record PromptChoice(string Label, object? Value)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>A question asked inside the project panel: a name, a folder, a choice or only a confirmation.</summary>
public sealed partial class ProjectPrompt(string question) : ViewModelBase
{
    /// <summary>What is asked, one line each.</summary>
    public IReadOnlyList<string> Lines { get; } = [question];

    /// <summary>Whether a text is asked.</summary>
    public bool HasText { get; init; }

    /// <summary>Whether a folder is asked too.</summary>
    public bool HasFolder { get; init; }

    /// <summary>The choices, when one is asked.</summary>
    public IReadOnlyList<PromptChoice> Choices { get; init; } = [];

    /// <summary>Whether a choice is asked.</summary>
    public bool HasChoices => Choices.Count > 0;

    /// <summary>The typed text.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>The typed folder.</summary>
    [ObservableProperty]
    private string _folder = string.Empty;

    /// <summary>The chosen item.</summary>
    [ObservableProperty]
    private PromptChoice? _choice;

    /// <summary>What to do with the answer.</summary>
    public required Func<ProjectPrompt, Task> Accept { get; init; }
}
