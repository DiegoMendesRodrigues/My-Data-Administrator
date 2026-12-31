using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Messages in a window, and "Generate UUID" at the place the user was typing.</summary>
public partial class MainWindow
{
    private Visual? _lastFocus;

    /// <summary>The message window that is open, if any.</summary>
    public MessageWindow? MessageDialog { get; private set; }

    private void StartMessages()
    {
        // The menu takes the focus when it opens: what counts is where the user was before.
        AddHandler(
            GotFocusEvent,
            (_, e) =>
            {
                if (e.Source is Visual visual && visual.FindAncestorOfType<Menu>(includeSelf: true) is null && visual is not MenuItem)
                {
                    _lastFocus = visual;
                }
            },
            RoutingStrategies.Bubble,
            handledEventsToo: true);
        Opened += (_, _) =>
        {
            UserNotices.Posted += OnNotice;
            if (Shell?.Updates is { } updates)
            {
                updates.Answered += OnUpdateAnswered;
            }
        };
        Closed += (_, _) =>
        {
            UserNotices.Posted -= OnNotice;
            if (Shell?.Updates is { } updates)
            {
                updates.Answered -= OnUpdateAnswered;
            }
        };
    }

    private void OnNotice(object? sender, UserNotice notice) => Dispatcher.UIThread.Post(() => ShowMessage(notice.IsError, notice.Text, notice.IsWarning));

    private void ShowMessage(bool isError, string text, bool isWarning = false)
    {
        if (!IsVisible || MessageDialog?.Message == text)
        {
            return;
        }

        var window = new MessageWindow(isError, text, isWarning);
        MessageDialog = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(MessageDialog, window))
            {
                MessageDialog = null;
            }
        };
        _ = window.ShowDialog(this);
    }

    /// <summary>The window with the answer of the last check for a new version, if it is open.</summary>
    public UpdateWindow? UpdateDialog { get; private set; }

    private void OnUpdateAnswered(object? sender, bool hasNewVersion)
    {
        if (!IsVisible || UpdateDialog is not null)
        {
            return;
        }

        var window = new UpdateWindow(hasNewVersion);
        UpdateDialog = window;
        window.Closed += (_, _) => UpdateDialog = null;
        _ = window.ShowDialog(this);
    }

    private void OnGenerateUuid(object? sender, RoutedEventArgs e) => GenerateUuid();

    /// <summary>Writes a new UUID where the user was: a text box, the SQL editor or the current cell; with none, shows it.</summary>
    private void GenerateUuid()
    {
        var uuid = Guid.NewGuid().ToString("D");
        var target = _lastFocus is { } last && TopLevel.GetTopLevel(last) == this ? last : null;
        var grid = Shell?.CurrentWorkspace?.ActiveTab?.SelectedResult;
        var view = target?.FindAncestorOfType<ResultGridView>(includeSelf: true);

        // The value panel and the cell of the grid change the cell itself; the change waits for "Save".
        if (view is not null && grid is { CanEditValue: true } && target is not TextBox { Name: not "ValueBox" })
        {
            grid.ValueEdit = uuid;
            grid.ApplyValueCommand.Execute(null);
        }
        else if (target is TextBox { IsReadOnly: false } box)
        {
            box.SelectedText = uuid;
            box.Focus();
        }
        else if (target?.FindAncestorOfType<TextArea>(includeSelf: true) is { } area && area.ReadOnlySectionProvider.CanInsert(area.Caret.Offset))
        {
            area.PerformTextInput(uuid);
            area.Focus();
        }
        else
        {
            _ = Clipboard?.SetTextAsync(uuid);
            ShowMessage(isError: false, Strings.Format(Strings.UuidCopied, uuid));
        }
    }
}
