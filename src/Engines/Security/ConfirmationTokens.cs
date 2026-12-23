using System.Collections.Concurrent;
using System.Security.Cryptography;
using MyDataAdministrator.Application.Abstractions.Security;

namespace MyDataAdministrator.Engines.Security;

/// <summary>
/// In-memory single-use confirmation tokens (ADR-MDA-015). A token is bound to the session and to the hash of the
/// exact text, valid for two minutes, and redeemed once; nothing is persisted.
/// </summary>
internal sealed class ConfirmationTokens(TimeProvider timeProvider) : IConfirmationTokens
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, (Guid SessionId, string SqlHash, DateTimeOffset ExpiresAt)> _issued = new();

    public ConfirmationTicket Issue(Guid sessionId, string sqlHash)
    {
        ArgumentNullException.ThrowIfNull(sqlHash);
        Sweep();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var expires = timeProvider.GetUtcNow().Add(Lifetime);
        _issued[token] = (sessionId, sqlHash, expires);
        return new ConfirmationTicket(token, expires);
    }

    public bool TryConsume(string token, Guid sessionId, string sqlHash, DateTimeOffset? presentedAt = null)
    {
        if (string.IsNullOrEmpty(token) || !_issued.TryRemove(token, out var entry))
        {
            return false;
        }

        return entry.SessionId == sessionId
            && string.Equals(entry.SqlHash, sqlHash, StringComparison.Ordinal)
            && entry.ExpiresAt > (presentedAt ?? timeProvider.GetUtcNow());
    }

    private void Sweep()
    {
        var now = timeProvider.GetUtcNow();
        foreach (var pair in _issued.Where(p => p.Value.ExpiresAt <= now))
        {
            _issued.TryRemove(pair.Key, out _);
        }
    }
}
