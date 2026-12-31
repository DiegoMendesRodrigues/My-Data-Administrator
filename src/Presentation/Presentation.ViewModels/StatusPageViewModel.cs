using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>A page that shows the message of its last action; an error also goes to the notices of the window.</summary>
public abstract partial class StatusPageViewModel : PageViewModel
{
    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Shows the message of an action.</summary>
    /// <param name="message">Message, already in the language of the interface.</param>
    /// <param name="error">Whether it is an error.</param>
    protected void ShowStatus(string message, bool error)
    {
        Status = message;
        StatusIsError = error;
        if (error)
        {
            UserNotices.Post(true, message);
        }
    }
}
