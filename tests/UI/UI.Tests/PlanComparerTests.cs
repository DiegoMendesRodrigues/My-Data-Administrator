using System.Runtime.CompilerServices;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Comparing two estimated plans (ADR-MDA-066).</summary>
public sealed class PlanComparerTests
{
    private static PlanNode Step(string operation, string? table = null, double? cost = null, params PlanNode[] children) =>
        new(operation, table, null, null, cost, [], children);

    [Fact]
    public void ShowsWhatWasAddedRemovedAndWhatChangedItsNumbers()
    {
        var kept = Step("Hash Join", cost: 30, children: [Step("Seq Scan", "a", 10), Step("Seq Scan", "b", 12)]);
        var current = Step("Hash Join", cost: 18, children: [Step("Seq Scan", "a", 10), Step("Index Scan", "b", 4)]);

        var lines = PlanComparer.Compare(kept, current);

        Assert.Equal(
            [PlanChange.Changed, PlanChange.Same, PlanChange.Removed, PlanChange.Added],
            lines.Select(l => l.Change));
        Assert.Contains("30 → 18", lines[0].Numbers, StringComparison.Ordinal);
        Assert.StartsWith("   − Seq Scan · b", lines[2].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void KeepingAPlanTellsTheOthersShown_AndTheShelfDoesNotHoldTheClosedOnes()
    {
        var shelf = new PlanShelf();
        var shown = new PlanViewModel(new PlanTreeDto(Step("Sort"), "raw", "estimated"), shelf);
        var closed = Show(shelf);
        var asked = 0;
        shown.CompareCommand.CanExecuteChanged += (_, _) => asked++;

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        shelf.Keep(Step("Sort"));

        Assert.Equal(1, asked);
        Assert.False(closed.IsAlive);

        // Not inlined, or the plan would still be in a local of the test.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Show(PlanShelf shelf) => new(new PlanViewModel(new PlanTreeDto(Step("Sort"), "raw", "estimated"), shelf));
    }

    [Fact]
    public void PlansWithAnotherRootAreShownWhole() =>
        Assert.Equal([PlanChange.Removed, PlanChange.Added], PlanComparer.Compare(Step("Sort"), Step("Seq Scan", "a")).Select(l => l.Change));
}
