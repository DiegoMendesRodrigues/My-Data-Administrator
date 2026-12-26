namespace MyDataAdministrator.Presentation.ViewModels.Services;

/// <summary>A message for the user about the result of something they asked for.</summary>
/// <param name="IsError">Whether it failed.</param>
/// <param name="Text">What happened.</param>
/// <param name="IsWarning">Whether it asks for attention without being a failure.</param>
public sealed record UserNotice(bool IsError, string Text, bool IsWarning = false);

/// <summary>
/// Where the view models announce the result of an action, which the main window shows in a dialog. Typing mistakes of a form,
/// progress and row counts stay where they happen. With no window listening, nothing happens.
/// </summary>
public static class UserNotices
{
    /// <summary>Raised for each message.</summary>
    public static event EventHandler<UserNotice>? Posted;

    private const int Remembered = 64;

    private static readonly List<UserNotice> Results = [];

    /// <summary>Whether the text was the result of an action that failed or not; <c>null</c> when it was not a result.</summary>
    public static bool? ErrorOf(string? text)
    {
        lock (Results)
        {
            return Results.FindLast(r => r.Text == text)?.IsError;
        }
    }

    /// <summary>Records the result shown in a status line, without announcing it.</summary>
    public static void Remember(bool isError, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        lock (Results)
        {
            Results.Add(new UserNotice(isError, text));
            if (Results.Count > Remembered)
            {
                Results.RemoveAt(0);
            }
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Raised when a result is recorded.</summary>
    public static event EventHandler? Changed;

    /// <summary>Announces a message.</summary>
    /// <param name="isError">Whether it is a failure.</param>
    /// <param name="text">The message.</param>
    /// <param name="isWarning">Whether it asks for attention without being a failure.</param>
    public static void Post(bool isError, string? text, bool isWarning = false)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            Remember(isError, text);
            Posted?.Invoke(null, new UserNotice(isError, text, isWarning));
        }
    }
}
