using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Application.Abstractions.Sessions;

namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>Counts the operations of one session and cancels them when it closes.</summary>
internal sealed class SessionLifetime : ISessionLifetime, IDisposable
{
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _closing = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _active;
    private bool _isClosing;

    public CancellationToken Closing => _closing.Token;

    public int ActiveOperations
    {
        get
        {
            lock (_gate)
            {
                return _active;
            }
        }
    }

    public bool IsClosing
    {
        get
        {
            lock (_gate)
            {
                return _isClosing;
            }
        }
    }

    public bool TryBeginOperation([NotNullWhen(true)] out IDisposable? operation)
    {
        lock (_gate)
        {
            if (_isClosing)
            {
                operation = null;
                return false;
            }

            _active++;
        }

        operation = new Operation(this);
        return true;
    }

    /// <summary>Stops new operations, cancels running ones and waits for them up to <paramref name="timeout"/>.</summary>
    /// <returns>True when every operation ended in time.</returns>
    public async Task<bool> BeginCloseAsync(TimeSpan timeout)
    {
        lock (_gate)
        {
            _isClosing = true;
            if (_active == 0)
            {
                _drained.TrySetResult();
            }
        }

        await _closing.CancelAsync().ConfigureAwait(false);
        try
        {
            await _drained.Task.WaitAsync(timeout).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public void Dispose() => _closing.Dispose();

    private void End()
    {
        lock (_gate)
        {
            _active--;
            if (_isClosing && _active == 0)
            {
                _drained.TrySetResult();
            }
        }
    }

    private sealed class Operation(SessionLifetime owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.End();
            }
        }
    }
}
