using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>A kind of AI provider in the list, with the mark that says whether it is on this computer or remote.</summary>
public sealed partial class AiKindChoice(string value, string label) : ObservableObject
{
    /// <summary>Whether a local one is on this computer; null while it is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFound), nameof(IsMissing), nameof(Mark))]
    private bool? _isAvailable;

    /// <summary>Stored value.</summary>
    public string Value { get; } = value;

    /// <summary>Text shown.</summary>
    public string Label { get; } = label;

    /// <summary>Whether it runs on another company's servers.</summary>
    public bool IsRemote => AiProviderKinds.IsRemote(Value);

    /// <summary>Local and found.</summary>
    public bool IsFound => IsAvailable == true;

    /// <summary>Local and not found.</summary>
    public bool IsMissing => IsAvailable == false;

    /// <summary>What the mark means.</summary>
    public string Mark => IsRemote ? Strings.AiMarkRemote : IsAvailable switch
    {
        true => Strings.AiMarkFound,
        false => Strings.AiMarkMissing,
        null => string.Empty,
    };
}
