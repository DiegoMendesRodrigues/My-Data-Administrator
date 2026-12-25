using System.Globalization;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>One session in the tree of who blocks whom; its children wait for it.</summary>
/// <param name="Id">Session id as the server gives it.</param>
/// <param name="Title">The session, or what holds the lock when it is not a session.</param>
/// <param name="Detail">User, state, wait and object.</param>
/// <param name="Query">Statement of the session, if known.</param>
/// <param name="CanEnd">Whether it is a session that can be ended.</param>
/// <param name="Children">The sessions that wait for this one.</param>
public sealed record LockNodeViewModel(string Id, string Title, string Detail, string? Query, bool CanEnd, IReadOnlyList<LockNodeViewModel> Children);

/// <summary>Builds the tree of who blocks whom from the waits (RF-MDA-050, ADR-MDA-042).</summary>
public static class LockTree
{
    // A session with two blockers appears under each one: the cap keeps a dense graph from growing without end.
    private const int MaxNodes = 2000;

    /// <summary>The roots first: the sessions that block and do not wait, those that hold more sessions on top.</summary>
    public static IReadOnlyList<LockNodeViewModel> Build(IReadOnlyList<LockInfoDto> locks)
    {
        ArgumentNullException.ThrowIfNull(locks);
        var waiters = locks.GroupBy(l => l.BlockingId).ToDictionary(g => g.Key, g => g.DistinctBy(l => l.BlockedId).ToList());
        var waiting = locks.Select(l => l.BlockedId).ToHashSet();
        var shown = new HashSet<string>();
        var budget = MaxNodes;
        var roots = new List<(LockNodeViewModel Node, int Held)>();

        // The second pass takes what is left: sessions that wait for each other have no root of their own.
        foreach (var id in waiters.Keys.Where(k => !waiting.Contains(k)).Concat(waiters.Keys))
        {
            if (shown.Contains(id))
            {
                continue;
            }

            var held = new HashSet<string>();
            var node = Node(id, null, [], held);
            roots.Add((node, held.Count));
        }

        return [.. roots.OrderByDescending(r => r.Held).Select(r => r.Node)];

        LockNodeViewModel Node(string id, LockInfoDto? wait, HashSet<string> path, HashSet<string> held)
        {
            budget--;
            shown.Add(id);
            var children = new List<LockNodeViewModel>();
            var cycle = !path.Add(id);
            if (!cycle)
            {
                foreach (var edge in waiters.GetValueOrDefault(id) ?? [])
                {
                    if (budget <= 0)
                    {
                        break;
                    }

                    held.Add(edge.BlockedId);
                    children.Add(Node(edge.BlockedId, edge, path, held));
                }

                path.Remove(id);
            }

            return Describe(id, wait, waiters.GetValueOrDefault(id)?[0], cycle, children);
        }
    }

    private static LockNodeViewModel Describe(string id, LockInfoDto? wait, LockInfoDto? blocks, bool cycle, List<LockNodeViewModel> children)
    {
        var special = id switch
        {
            "0" => Strings.MonitorLockPrepared,
            "-2" => Strings.MonitorLockOrphan,
            "-3" => Strings.MonitorLockRecovery,
            _ => null,
        };
        var parts = new List<string>();
        Add(wait?.BlockedUser ?? blocks?.BlockerUser);
        if (wait is null && blocks is not null)
        {
            Add(blocks.BlockerState);
            Add(blocks.BlockerOpenTransaction ? Strings.MonitorLockOpenTransaction : null);
        }

        if (wait?.WaitSeconds is { } seconds)
        {
            Add(Strings.Format(wait.WaitEstimated ? Strings.MonitorLockWaitingAbout : Strings.MonitorLockWaiting, seconds.ToString(CultureInfo.CurrentCulture)));
        }

        Add(wait?.ObjectName);
        Add(wait?.LockMode);
        if (children.Count > 0)
        {
            Add(Strings.Format(Strings.MonitorLockHolds, children.Count));
        }

        Add(cycle ? Strings.MonitorLockCycle : null);
        return new LockNodeViewModel(
            id,
            special ?? Strings.Format(Strings.MonitorLockSession, id),
            string.Join(" · ", parts),
            blocks?.BlockerQuery ?? wait?.BlockedQuery,
            special is null,
            children);

        void Add(string? part)
        {
            if (!string.IsNullOrEmpty(part))
            {
                parts.Add(part);
            }
        }
    }
}
