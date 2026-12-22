using System.Collections.Concurrent;

namespace MyDataAdministrator.Application.Ai;

/// <summary>What a preview keeps until it is sent: facts for the audit and the values to put back. Memory only.</summary>
internal sealed record PendingSend(string ConnectorId, int Level, int MaskedValues, IReadOnlyDictionary<string, string> Originals, DateTimeOffset CreatedAtUtc);

/// <summary>Previews waiting for approval, by token.</summary>
internal sealed class AiPendingSends
{
    private const int Max = 32;

    private readonly ConcurrentDictionary<string, PendingSend> _items = new(StringComparer.Ordinal);

    public void Add(string token, PendingSend send)
    {
        while (_items.Count >= Max && _items.MinBy(p => p.Value.CreatedAtUtc) is { Key: { } oldest })
        {
            _items.TryRemove(oldest, out _);
        }

        _items[token] = send;
    }

    public PendingSend? Take(string token) => _items.TryRemove(token, out var send) ? send : null;
}
