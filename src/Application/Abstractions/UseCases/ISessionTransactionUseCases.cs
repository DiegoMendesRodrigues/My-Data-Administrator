using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The transaction of a session as the interface shows it.</summary>
/// <param name="Supported">Whether the session may stop committing on its own.</param>
/// <param name="Manual">Whether it did.</param>
/// <param name="IsolationLevel">Level of the next transaction, or the default.</param>
/// <param name="OpenedAt">When the open transaction started; null when none is open.</param>
/// <param name="Statements">Changes run in it.</param>
public sealed record SessionTransactionDto(bool Supported, bool Manual, string? IsolationLevel, DateTimeOffset? OpenedAt, int Statements);

/// <summary>Manual transaction control (ADR-MDA-089).</summary>
public interface ISessionTransactionUseCases
{
    /// <summary>The state of the session.</summary>
    Result<SessionTransactionDto> Get(Guid sessionId);

    /// <summary>Turns automatic commit off or on; refused while a transaction is open.</summary>
    Result<SessionTransactionDto> SetManual(Guid sessionId, bool manual, string? isolationLevel);

    /// <summary>Commits the open transaction. Never repeated: a lost answer is <c>transaction.commit_unknown</c>.</summary>
    Task<Result<SessionTransactionDto>> CommitAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Undoes the open transaction.</summary>
    Task<Result<SessionTransactionDto>> RollbackAsync(Guid sessionId, CancellationToken cancellationToken);
}
