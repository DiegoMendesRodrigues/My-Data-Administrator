using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Tests;

public sealed class LockTreeTests
{
    private static LockInfoDto Wait(string blocked, string blocking) => new(blocked, blocking, 5, "X", "t", "UPDATE t");

    [Fact]
    public void AChain_HasTheBlockerThatDoesNotWaitAtTheTop()
    {
        var roots = LockTree.Build([Wait("70", "62"), Wait("62", "51"), Wait("64", "51")]);

        var root = Assert.Single(roots);
        Assert.Equal("51", root.Id);
        Assert.Equal(["62", "64"], root.Children.Select(c => c.Id));
        Assert.Equal("70", Assert.Single(root.Children[0].Children).Id);
    }

    [Fact]
    public void TheRootThatHoldsMoreSessions_ComesFirst()
    {
        var roots = LockTree.Build([Wait("2", "1"), Wait("4", "3"), Wait("5", "3")]);

        Assert.Equal(["3", "1"], roots.Select(r => r.Id));
    }

    [Fact]
    public void ASessionWithTwoBlockers_AppearsUnderEach()
    {
        var roots = LockTree.Build([Wait("9", "1"), Wait("9", "2")]);

        Assert.Equal(2, roots.Count);
        Assert.All(roots, r => Assert.Equal("9", Assert.Single(r.Children).Id));
    }

    [Fact]
    public void SessionsThatWaitForEachOther_AreShownOnceAndStop()
    {
        var root = Assert.Single(LockTree.Build([Wait("1", "2"), Wait("2", "1")]));

        var again = Assert.Single(Assert.Single(root.Children).Children);
        Assert.Equal(root.Id, again.Id);
        Assert.Empty(again.Children);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("-3")]
    public void WhatIsNotASession_CannotBeEnded(string holder)
    {
        var root = Assert.Single(LockTree.Build([Wait("7", holder)]));

        Assert.False(root.CanEnd);
        Assert.True(root.Children[0].CanEnd);
    }
}
