using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Items;

/// <summary>
/// The window that edits one item (component C7 of the Phase 11 plan): content, what will change, confirmation and the state
/// of the write. A document and a key share everything but the content.
/// </summary>
public abstract partial class ItemEditViewModel : ViewModelBase
{
    private readonly Func<Task> _saved;

    private protected ItemEditViewModel(SessionWorkspaceViewModel workspace, string title, Func<Task> saved)
    {
        Workspace = workspace;
        Title = title;
        _saved = saved;
    }

    private protected SessionWorkspaceViewModel Workspace { get; }

    private protected Guid SessionId => Workspace.Session.SessionId.Value;

    /// <summary>Window title.</summary>
    public string Title { get; }

    /// <summary>The operation running: reading or waiting for the server.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Message about the last read or write.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Why the item cannot be changed; <c>null</c> when it can.</summary>
    [ObservableProperty]
    private string? _notice;

    /// <summary>Lines of the confirmation on screen; <c>null</c> when nothing waits.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfirmation))]
    private IReadOnlyList<string>? _confirmationLines;

    /// <summary>Whether something waits for the confirmation.</summary>
    public bool HasConfirmation => ConfirmationLines is not null;

    /// <summary>Whether the item should be read again (conflict or unknown result).</summary>
    [ObservableProperty]
    private bool _canReload;

    /// <summary>Whether a read or write is going on.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Label.</summary>
    public string ConfirmText => Strings.ItemConfirm;

    /// <summary>Label.</summary>
    public string DismissText => Strings.ConfirmCancel;

    /// <summary>Label.</summary>
    public string ReloadText => Strings.ItemReload;

    /// <summary>Label.</summary>
    public string CloseText => Strings.ItemClose;

    /// <summary>Raised when the window has nothing left to show.</summary>
    public event EventHandler? CloseRequested;

    private Func<CancellationToken, Task<Result<Unit>>>? _pending;
    private bool _pendingRemovesItem;

    /// <summary>Reads the item when the window opens.</summary>
    public abstract Task LoadAsync();

    private protected void Fail(Error error)
    {
        Status = error.Code switch
        {
            ItemEditErrors.ConflictCode => Strings.ItemConflict,
            ItemEditErrors.ResultUnknownCode => Strings.ItemResultUnknown,
            ItemEditErrors.RejectedCode => Strings.Format(Strings.ItemRejected, Messages.Translate(error.Message)),
            _ => Strings.Format(Strings.ItemFailed, ErrorTexts.Describe(error.Code, error.Message)),
        };
        StatusIsError = true;
        CanReload = error.Code is ItemEditErrors.ConflictCode or ItemEditErrors.ResultUnknownCode or ItemEditErrors.MarkerLeftCode;
        UserNotices.Post(true, Status);
    }

    /// <summary>Forgets the confirmation on screen: what it describes is no longer what would be written.</summary>
    private protected void DropConfirmation()
    {
        _pending = null;
        ConfirmationLines = null;
    }

    /// <summary>Shows what will be written and waits for the user.</summary>
    private protected void Ask(
        ConfirmationRequestDto confirmation, IEnumerable<string> details, Func<CancellationToken, Task<Result<Unit>>> send, bool removesItem)
    {
        var question = new ConfirmationPromptViewModel(confirmation, Strings.ItemConfirm);
        _pending = send;
        _pendingRemovesItem = removesItem;
        ConfirmationLines = [question.Message, Strings.ItemNoUndo, .. details];
        Status = null;
        StatusIsError = false;
        CanReload = false;
    }

    [RelayCommand]
    private void Dismiss() => DropConfirmation();

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (_pending is not { } send)
        {
            return;
        }

        var removes = _pendingRemovesItem;
        DropConfirmation();
        IsBusy = true;
        try
        {
            // Once it leaves, the write is not cancellable: the screen says it waits for the server.
            Result<Unit> result;
            using (var run = Operation.Begin(Strings.ItemWaitingServer, cancellable: false))
            {
                result = await send(run.Token);
            }

            if (result.IsFailure)
            {
                if (result.IsCancelled)
                {
                    Status = Strings.ItemCancelled;
                    return;
                }

                Fail(result.Error!);
                return;
            }

            Status = Strings.ItemSaved;
            StatusIsError = false;
            UserNotices.Post(false, Status);
            await _saved();
            if (removes)
            {
                CloseRequested?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                await LoadAsync();
                Status = Strings.ItemSaved;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        DropConfirmation();
        Status = null;
        StatusIsError = false;
        CanReload = false;
        await LoadAsync();
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
