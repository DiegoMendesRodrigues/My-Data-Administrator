using MyDataAdministrator.Application.Abstractions.Sessions;

namespace MyDataAdministrator.Application.Common;

/// <summary>One operation that uses a source and a target session: neither closes under it, and closing either cancels it.</summary>
internal sealed class SessionPairOperation : IDisposable
{
    private readonly IDisposable _source;
    private readonly IDisposable _target;
    private readonly CancellationTokenSource _linked;

    private SessionPairOperation(IDisposable source, IDisposable target, CancellationTokenSource linked) =>
        (_source, _target, _linked) = (source, target, linked);

    /// <summary>Cancelled by the caller or when one of the sessions closes.</summary>
    public CancellationToken Token => _linked.Token;

    /// <summary>Begins the operation on both sessions, or returns <c>null</c> when one of them is closing.</summary>
    public static SessionPairOperation? TryBegin(SessionHandle source, SessionHandle target, CancellationToken cancellationToken)
    {
        if (!source.Lifetime.TryBeginOperation(out var sourceOperation))
        {
            return null;
        }

        if (!target.Lifetime.TryBeginOperation(out var targetOperation))
        {
            sourceOperation.Dispose();
            return null;
        }

        return new SessionPairOperation(
            sourceOperation, targetOperation,
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, source.Lifetime.Closing, target.Lifetime.Closing));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _linked.Dispose();
        _target.Dispose();
        _source.Dispose();
    }
}
