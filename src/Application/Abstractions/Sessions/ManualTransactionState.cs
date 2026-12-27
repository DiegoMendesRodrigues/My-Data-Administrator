namespace MyDataAdministrator.Application.Abstractions.Sessions;

/// <summary>
/// The manual transaction of one session (ADR-MDA-089): whether the session stopped committing on its own and whether a
/// transaction is open. It lives and dies with the <see cref="SessionHandle"/>.
/// </summary>
public sealed class ManualTransactionState
{
    /// <summary>The session does not commit on its own: the first change opens a transaction.</summary>
    public bool Manual { get; set; }

    /// <summary>Isolation level of the next transaction, or the default of the server.</summary>
    public string? IsolationLevel { get; set; }

    /// <summary>When the open transaction started; null when none is open.</summary>
    public DateTimeOffset? OpenedAt { get; private set; }

    /// <summary>Changes run in the open transaction.</summary>
    public int Statements { get; private set; }

    /// <summary>Whether a transaction is open and nothing else may write on the session.</summary>
    public bool IsOpen => OpenedAt is not null;

    /// <summary>A transaction started.</summary>
    public void Opened(DateTimeOffset at)
    {
        OpenedAt = at;
        Statements = 0;
    }

    /// <summary>One more change ran in the transaction.</summary>
    public void Ran() => Statements++;

    /// <summary>The transaction ended, whichever way.</summary>
    public void Closed()
    {
        OpenedAt = null;
        Statements = 0;
    }
}
