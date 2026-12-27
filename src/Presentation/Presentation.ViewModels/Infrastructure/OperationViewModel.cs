using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>
/// The operation a page is running (component C1 of the Phase 11 plan): stage, count, bar and Cancel. The bar is determinate
/// only when the total is known, and shows after half a second so that a short operation does not blink.
/// </summary>
public sealed partial class OperationViewModel(TimeProvider? time = null) : ObservableObject
{
    /// <summary>How long an operation runs before the panel shows.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(500);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private Run? _run;

    /// <summary>Whether something is running, from its first moment.</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>Whether the panel is showing.</summary>
    [ObservableProperty]
    private bool _isShown;

    /// <summary>What is being done.</summary>
    [ObservableProperty]
    private string? _stage;

    /// <summary>How far it is, in words.</summary>
    [ObservableProperty]
    private string? _detail;

    /// <summary>Whether no total is known.</summary>
    [ObservableProperty]
    private bool _isIndeterminate = true;

    /// <summary>Share done, from 0 to 100; meaningful only when the total is known.</summary>
    [ObservableProperty]
    private double _percent;

    /// <summary>Whether the running operation can be stopped.</summary>
    [ObservableProperty]
    private bool _isCancellable = true;

    /// <summary>Cancel button.</summary>
    public string CancelText => Strings.GridCancel;

    /// <summary>Starts an operation; dispose the result when it ends.</summary>
    public Run Begin(string stage, bool cancellable = true)
    {
        IsCancellable = cancellable;
        _run?.Dispose();
        var run = _run = new Run(this);
        Stage = stage;
        Detail = null;
        IsIndeterminate = true;
        Percent = 0;
        IsShown = false;
        IsRunning = true;
        CancelCommand.NotifyCanExecuteChanged();
        _ = ShowLaterAsync(run);
        return run;
    }

    private async Task ShowLaterAsync(Run run)
    {
        // The wait ends with the operation, so that nothing is left to run on a thread that may be gone.
        await Task.Delay(Delay, _time, run.Ended)
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (_run == run)
        {
            IsShown = true;
        }
    }

    private bool CanCancel() => _run is { IsCancellationRequested: false };

    /// <summary>Asks the operation to stop.</summary>
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        _run?.Cancel();
        CancelCommand.NotifyCanExecuteChanged();
    }

    private void End(Run run)
    {
        if (_run != run)
        {
            return;
        }

        _run = null;
        IsShown = false;
        IsRunning = false;
        CancelCommand.NotifyCanExecuteChanged();
    }

    /// <summary>One running operation.</summary>
    public sealed class Run : IDisposable
    {
        private readonly OperationViewModel _owner;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly CancellationTokenSource _ended = new();
        private bool _disposed;

        internal Run(OperationViewModel owner)
        {
            _owner = owner;
            Token = _cancellation.Token;
        }

        /// <summary>Cancelled by the Cancel button.</summary>
        public CancellationToken Token { get; }

        internal CancellationToken Ended => _ended.Token;

        internal bool IsCancellationRequested => Token.IsCancellationRequested;

        /// <summary>
        /// Receives the progress of the operation on the thread that asks for it; <paramref name="describe"/> turns a report into
        /// the stage and the count shown.
        /// </summary>
        public IProgress<OperationProgress> Progress(Func<OperationProgress, (string Stage, string? Detail)> describe)
        {
            ArgumentNullException.ThrowIfNull(describe);
            return new Progress<OperationProgress>(report =>
            {
                // A report that arrives after the end belongs to nothing.
                if (_owner._run != this)
                {
                    return;
                }

                var (stage, detail) = describe(report);
                _owner.Stage = stage;
                _owner.Detail = detail;
                _owner.IsIndeterminate = report.Total is not > 0 || report.Completed is null;
                _owner.Percent = _owner.IsIndeterminate ? 0 : Math.Clamp(report.Completed!.Value * 100d / report.Total!.Value, 0, 100);
            });
        }

        // Whoever keeps the run may ask it to stop after it ended, as a window that closes does.
        internal void Cancel()
        {
            if (!_disposed)
            {
                _cancellation.Cancel();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner.End(this);
            _ended.Cancel();
            _cancellation.Dispose();
        }
    }
}
