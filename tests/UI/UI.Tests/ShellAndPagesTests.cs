using System.Globalization;
using System.Reflection;
using System.Resources;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Tests;

public sealed class ShellAndPagesTests
{
    private static readonly AppInfo Info = new("0.1.0", "/data/mda");

    private static ConnectionProfileDto Dto(string name, bool readOnly = false) =>
        new(Guid.NewGuid(), name, "sqlite", "Local", "None", "C:/app.db", null, null, readOnly, false, 15, false);

    [Fact]
    public void Shell_StartsOnHomeAndListsPagesInOrder()
    {
        var shell = new ShellViewModel(new HomeViewModel(), new ConnectionsViewModel(new FakeRunner()), new AboutViewModel(Info));

        Assert.IsType<HomeViewModel>(shell.CurrentPage);
        Assert.Collection(
            shell.Pages,
            p => Assert.IsType<HomeViewModel>(p),
            p => Assert.IsType<ConnectionsViewModel>(p),
            p => Assert.IsType<AboutViewModel>(p));
    }

    [Fact]
    public async Task NavigatingToConnections_LoadsProfiles()
    {
        var runner = new FakeRunner { Result = new ConnectionProfileDto[] { Dto("Alpha", readOnly: true), Dto("Beta") } };
        var connections = new ConnectionsViewModel(runner);
        var shell = new ShellViewModel(new HomeViewModel(), connections, new AboutViewModel(Info));

        shell.CurrentPage = connections;
        await shell.LastNavigation;

        Assert.Equal(["Alpha", "Beta"], connections.Connections.Select(c => c.Name));
        Assert.True(connections.Connections[0].ReadOnly);
        Assert.Equal("sqlite · C:/app.db", connections.Connections[0].Details);
        Assert.False(connections.IsEmpty);
        Assert.False(connections.IsLoading);
        Assert.False(connections.HasError);
    }

    [Fact]
    public async Task Connections_EmptyList_ShowsEmptyState()
    {
        var connections = new ConnectionsViewModel(new FakeRunner { Result = Array.Empty<ConnectionProfileDto>() });

        await connections.RefreshCommand.ExecuteAsync(null);

        Assert.True(connections.IsEmpty);
    }

    [Fact]
    public async Task Connections_Failure_ShowsErrorAndClearsList()
    {
        var runner = new FakeRunner { Result = new[] { Dto("Old") } };
        var connections = new ConnectionsViewModel(runner);
        await connections.RefreshCommand.ExecuteAsync(null);

        runner.Result = new Error("storage.read_failed", "Disk unavailable.", ErrorCategory.LocalStorage);
        await connections.RefreshCommand.ExecuteAsync(null);

        Assert.True(connections.HasError);
        Assert.Contains("Disk unavailable.", connections.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(connections.Connections);
        Assert.False(connections.IsEmpty);
    }

    [Fact]
    public void About_ShowsVersionAndDataFolder()
    {
        var about = new AboutViewModel(Info);

        Assert.Contains("0.1.0", about.Version, StringComparison.Ordinal);
        Assert.Contains("/data/mda", about.DataFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void Strings_EveryKeyExistsInBothLanguages()
    {
        var keys = typeof(Strings).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name)
            .ToArray();
        var manager = new ResourceManager("MyDataAdministrator.Presentation.Resources.Strings", typeof(Strings).Assembly);
        var neutral = manager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        var english = manager.GetResourceSet(CultureInfo.GetCultureInfo("en"), createIfNotExists: true, tryParents: false)!;

        Assert.NotEmpty(keys);
        Assert.All(keys, k =>
        {
            Assert.False(string.IsNullOrWhiteSpace(neutral.GetString(k)), $"pt-BR missing {k}");
            Assert.False(string.IsNullOrWhiteSpace(english.GetString(k)), $"en missing {k}");
        });
    }

    [Fact]
    public void Strings_FollowUiCulture()
    {
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Connections", Strings.NavConnections);
            Strings.Culture = CultureInfo.GetCultureInfo("pt-BR");
            Assert.Equal("Conexões", Strings.NavConnections);
        }
        finally
        {
            Strings.Culture = previous;
        }
    }

    private sealed class FakeRunner : IUseCaseRunner
    {
        public Result<IReadOnlyList<ConnectionProfileDto>> Result { get; set; } = Array.Empty<ConnectionProfileDto>();

        public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
            where TUseCase : notnull
        {
            Assert.Equal(typeof(IListConnectionsUseCase), typeof(TUseCase));
            return Task.FromResult((TResult)(object)Result);
        }
    }
}
