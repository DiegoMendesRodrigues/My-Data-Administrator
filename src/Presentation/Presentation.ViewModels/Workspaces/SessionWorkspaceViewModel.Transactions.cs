using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>Automatic commit, Commit and Rollback of the session (ADR-MDA-089).</summary>
public sealed partial class SessionWorkspaceViewModel
{
    /// <summary>After this long an open transaction is said to hold locks on the server.</summary>
    public static readonly TimeSpan LongTransaction = TimeSpan.FromMinutes(5);

    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    private SessionTransactionDto _transaction = new(false, false, null, null, 0);

    /// <summary>Whether this session may stop committing on its own.</summary>
    public bool CanControlTransaction => _transaction.Supported;

    /// <summary>Whether the session commits on its own.</summary>
    public bool IsAutoCommit
    {
        get => !_transaction.Manual;
        set
        {
            if (value != _transaction.Manual)
            {
                return;
            }

            _ = SetManualAsync(!value);
        }
    }

    /// <summary>Whether the session commits manually.</summary>
    public bool IsManualCommit => _transaction.Manual;

    /// <summary>Whether a transaction is open.</summary>
    public bool HasOpenTransaction => _transaction.OpenedAt is not null;

    /// <summary>Levels that can be asked for; the first is the one of the server.</summary>
    public IReadOnlyList<string> IsolationLevels { get; } =
        [Strings.TransactionDefaultIsolation, "READ UNCOMMITTED", "READ COMMITTED", "REPEATABLE READ", "SERIALIZABLE"];

    /// <summary>Level of the next transaction.</summary>
    public string SelectedIsolation
    {
        get => _transaction.IsolationLevel ?? IsolationLevels[0];
        set
        {
            if (value is null || value == SelectedIsolation || !_transaction.Manual)
            {
                return;
            }

            _ = SetManualAsync(true, value);
        }
    }

    /// <summary>What is pending and for how long; empty without an open transaction.</summary>
    public string TransactionNotice
    {
        get
        {
            if (_transaction.OpenedAt is not { } opened)
            {
                return string.Empty;
            }

            var age = Clock.GetUtcNow() - opened;
            var text = Strings.Format(Strings.TransactionOpenNotice, _transaction.Statements, (int)age.TotalMinutes);
            return age < LongTransaction ? text : text + " " + Strings.TransactionLongWarning;
        }
    }

    /// <summary>Whether a commit or a rollback is on its way.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    [NotifyCanExecuteChangedFor(nameof(RollbackCommand))]
    private bool _isEndingTransaction;

    /// <summary>Label.</summary>
    public string AutoCommitText => Strings.TransactionAutoCommit;

    /// <summary>Label.</summary>
    public string CommitText => Strings.TransactionCommit;

    /// <summary>Label.</summary>
    public string RollbackText => Strings.TransactionRollback;

    /// <summary>Label.</summary>
    public string CommitAndCloseText => Strings.TransactionCommitAndClose;

    /// <summary>Label.</summary>
    public string RollbackAndCloseText => Strings.TransactionRollbackAndClose;

    /// <summary>Label.</summary>
    public string IsolationText => Strings.TransactionIsolation;

    /// <summary>Reads the state of the transaction again.</summary>
    internal async Task RefreshTransactionAsync()
    {
        var state = await _useCases.RunAsync<ISessionTransactionUseCases, Result<SessionTransactionDto>>(
            uc => Task.FromResult(uc.Get(Session.SessionId.Value)));
        if (state.IsSuccess)
        {
            Show(state.Value);
        }
    }

    /// <summary>Updates the age of the open transaction.</summary>
    internal void TickTransaction()
    {
        if (HasOpenTransaction)
        {
            OnPropertyChanged(nameof(TransactionNotice));
        }
    }

    /// <summary>Turns automatic commit on or off (menu and shortcut).</summary>
    [RelayCommand]
    private Task ToggleAutoCommitAsync() => SetManualAsync(!_transaction.Manual);

    private bool CanEndTransaction => HasOpenTransaction && !IsEndingTransaction;

    /// <summary>Commits what is pending.</summary>
    [RelayCommand(CanExecute = nameof(CanEndTransaction))]
    private Task CommitAsync() => EndTransactionAsync(commit: true);

    /// <summary>Undoes what is pending.</summary>
    [RelayCommand(CanExecute = nameof(CanEndTransaction))]
    private Task RollbackAsync() => EndTransactionAsync(commit: false);

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task CommitAndCloseAsync() => EndAndCloseAsync(commit: true);

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task RollbackAndCloseAsync() => EndAndCloseAsync(commit: false);

    private async Task EndAndCloseAsync(bool commit)
    {
        // A commit that failed keeps the session, so that the answer is read.
        if (await EndTransactionAsync(commit))
        {
            HasPendingSessionClose = false;
            await CloseSessionAsync(discardChanges: true);
        }
    }

    private async Task SetManualAsync(bool manual, string? isolation = null)
    {
        var level = isolation ?? SelectedIsolation;
        var result = await _useCases.RunAsync<ISessionTransactionUseCases, Result<SessionTransactionDto>>(
            uc => Task.FromResult(uc.SetManual(Session.SessionId.Value, manual, level == IsolationLevels[0] ? null : level)));
        if (result.IsSuccess)
        {
            Show(result.Value);
            return;
        }

        ActiveTab.ShowStatus(ErrorTexts.Describe(result.Error.Code, result.Error.Message), error: true);
        Show(_transaction);
    }

    private async Task<bool> EndTransactionAsync(bool commit)
    {
        IsEndingTransaction = true;
        try
        {
            var id = Session.SessionId.Value;
            var result = await _useCases.RunAsync<ISessionTransactionUseCases, Result<SessionTransactionDto>>(
                uc => commit ? uc.CommitAsync(id, CancellationToken.None) : uc.RollbackAsync(id, CancellationToken.None));
            var text = result.IsSuccess
                ? commit ? Strings.TransactionCommitted : Strings.TransactionRolledBack
                : ErrorTexts.Describe(result.Error.Code, result.Error.Message);
            ActiveTab.ShowStatus(text, error: result.IsFailure);
            UserNotices.Post(result.IsFailure, text);
            await RefreshTransactionAsync();
            return result.IsSuccess;
        }
        finally
        {
            IsEndingTransaction = false;
        }
    }

    private void Show(SessionTransactionDto state)
    {
        _transaction = state;
        foreach (var name in new[]
        {
            nameof(CanControlTransaction), nameof(IsAutoCommit), nameof(IsManualCommit), nameof(HasOpenTransaction),
            nameof(SelectedIsolation), nameof(TransactionNotice),
        })
        {
            OnPropertyChanged(name);
        }

        CommitCommand.NotifyCanExecuteChanged();
        RollbackCommand.NotifyCanExecuteChanged();
    }
}
