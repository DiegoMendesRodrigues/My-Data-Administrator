using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>Empties one logical database with <c>FLUSHDB</c>, sent once (ADR-MDA-098). Nothing else about containers.</summary>
internal sealed class RedisContainerAdmin : IContainerAdminProvider
{
    public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind> { ContainerActionKind.EmptyContainer };

    public Task<Result<string>> ReadDefinitionAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(RedisErrors.Unsupported("definitions"));

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var number = Number(action);
        return number.IsFailure
            ? number.Error!
            : new ContainerPlan(string.Create(CultureInfo.InvariantCulture, $"SELECT {number.Value} / FLUSHDB"), []);
    }

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        if (!redis.IsOpen)
        {
            return RedisErrors.SessionClosed;
        }

        if (redis.ReadOnly)
        {
            return RedisErrors.ReadOnly;
        }

        var number = Number(action);
        if (number.IsFailure)
        {
            return number.Error!;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        // In a cluster one server holds only part of the keys: emptying one of them would be half done.
        var primaries = redis.Multiplexer.GetServers().Where(s => !s.IsReplica).ToArray();
        if (primaries.Length != 1 || primaries[0].ServerType == ServerType.Cluster)
        {
            return RedisErrors.Unsupported("emptying a database of a cluster");
        }

        try
        {
            await primaries[0].FlushDatabaseAsync(number.Value).WaitAsync(cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (Exception ex) when (ex is RedisServerException or RedisCommandException)
        {
            return ItemEditErrors.Rejected(ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    private static Result<int> Number(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var parts = action.ObjectId.Split('/');
        return action.Kind == ContainerActionKind.EmptyContainer && parts is ["catalog" or "table", var text]
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number <= 255
                ? number
                : RedisErrors.Unsupported("this action");
    }
}
