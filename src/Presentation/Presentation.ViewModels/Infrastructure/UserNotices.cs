namespace MyDataAdministrator.Presentation.ViewModels.Services;

/// <summary>A message for the user about the result of something they asked for.</summary>
/// <param name="IsError">Whether it failed.</param>
/// <param name="Text">What happened.</param>
public sealed record UserNotice(bool IsError, string Text);

/// <summary>
/// Where the view models announce the result of an action, which the main window shows in a dialog. Typing mistakes of a form,
/// progress and row counts stay where they happen. With no window listening, nothing happens.
/// </summary>
public static class UserNotices
{
    /// <summary>Raised for each message.</summary>
    public static event EventHandler<UserNotice>? Posted;

    /// <summary>Announces a message.</summary>
    public static void Post(bool isError, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            Posted?.Invoke(null, new UserNotice(isError, text));
        }
    }
}
