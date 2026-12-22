namespace MyDataAdministrator.Application.Ai;

/// <summary>A brake against runaway requests (and costs): a fixed number per provider per minute.</summary>
internal sealed class AiRateLimiter(TimeProvider timeProvider)
{
    internal const int PerMinute = 20;

    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _sent = [];
    private readonly Lock _gate = new();

    public bool TryAcquire(Guid providerId)
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            if (!_sent.TryGetValue(providerId, out var times))
            {
                _sent[providerId] = times = new Queue<DateTimeOffset>();
            }

            while (times.Count > 0 && now - times.Peek() >= TimeSpan.FromMinutes(1))
            {
                times.Dequeue();
            }

            if (times.Count >= PerMinute)
            {
                return false;
            }

            times.Enqueue(now);
            return true;
        }
    }
}
