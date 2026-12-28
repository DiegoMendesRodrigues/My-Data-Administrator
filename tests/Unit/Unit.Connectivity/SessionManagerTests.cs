using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Engines.Connectivity;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Connectivity;

public sealed class SessionManagerTests : IAsyncDisposable
{
    private readonly StubConnector _connector = new("stub");
    private readonly StubRepository _repository = new();
    private readonly StubSecretStore _secrets = new();
    private readonly ServiceProvider _provider;

    public SessionManagerTests()
    {
        _provider = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddScoped<IConnectionProfileRepository>(_ => _repository)
            .AddSingleton<ISecretStore>(_secrets)
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Networking.ITunnelFactory, NoTunnels>()
            .AddSingleton<IDatabaseConnector>(_connector)
            .AddMdaConnectivity(new ConnectivityOptions(MaxSessionsPerConnection: 2, CloseTimeout: TimeSpan.FromSeconds(2)))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ISessionManager Manager => _provider.GetRequiredService<ISessionManager>();

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    // The window has closed when the host is disposed: whatever is posted to its thread never runs again.
    [Fact]
    public async Task Dispose_WithOpenSessions_DoesNotWaitForAThreadThatNoLongerRuns()
    {
        var profile = _repository.Add();
        Assert.True((await Manager.OpenAsync(profile.Id, Ct)).IsSuccess);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new StoppedContext());
            _provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            finished.SetResult();
        })
        { IsBackground = true };

        thread.Start();

        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    private sealed class StoppedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    [Fact]
    public async Task Open_RegistersSessionWithContextCapabilitiesAndLifetime()
    {
        var profile = _repository.Add();

        var handle = (await Manager.OpenAsync(profile.Id, Ct)).Value;

        Assert.Equal(profile.Id, handle.Context.ConnectionId);
        Assert.Equal(profile.Id, handle.Session.Descriptor.ConnectionId);
        Assert.Same(_connector, handle.Connector);
        Assert.True(handle.Capabilities.GetState("query.execute") == Domain.Capabilities.CapabilityState.Complete);
        Assert.True(Manager.TryGet(handle.Session.Descriptor.SessionId, out var found));
        Assert.Same(handle, found);
        Assert.Single(Manager.GetActiveSessions());
        Assert.True(handle.Lifetime.TryBeginOperation(out var operation));
        operation.Dispose();
    }

    [Fact]
    public async Task Open_WithSecret_PassesLeaseAndDisposesItAfterOpening()
    {
        var profile = _repository.Add(secret: new SecretReference("stub", SecretKeys.New()));

        await Manager.OpenAsync(profile.Id, Ct);

        var lease = Assert.Single(_secrets.Leases);
        Assert.Same(lease, _connector.OpenedWith.Single().Secret);
        Assert.True(lease.IsDisposed);
    }

    [Fact]
    public async Task Open_SecretFailure_IsReturnedAndNoSessionOpens()
    {
        var profile = _repository.Add(secret: new SecretReference("stub", SecretKeys.New()));
        _secrets.AcquireError = SecretStoreErrors.Unavailable("no keyring");

        var result = await Manager.OpenAsync(profile.Id, Ct);

        Assert.Equal("secret.store_unavailable", result.Error!.Code);
        Assert.Empty(_connector.OpenedWith);
        Assert.Empty(Manager.GetActiveSessions());
    }

    [Fact]
    public async Task Open_UnknownProfileOrConnector_Fails()
    {
        Assert.Equal(ErrorCategory.NotFound, (await Manager.OpenAsync(ConnectionId.New(), Ct)).Error!.Category);

        var orphan = _repository.Add(connectorId: "missing");
        Assert.Equal("connection.connector_unknown", (await Manager.OpenAsync(orphan.Id, Ct)).Error!.Code);
    }

    [Fact]
    public async Task Open_EnforcesLimitPerConnection_AndFreesSlotOnClose()
    {
        var profile = _repository.Add();
        var other = _repository.Add();
        var first = (await Manager.OpenAsync(profile.Id, Ct)).Value;
        await Manager.OpenAsync(profile.Id, Ct);

        var third = await Manager.OpenAsync(profile.Id, Ct);
        Assert.Equal("session.limit_reached", third.Error!.Code);
        Assert.True((await Manager.OpenAsync(other.Id, Ct)).IsSuccess);

        await Manager.CloseAsync(first.Session.Descriptor.SessionId, Ct);
        Assert.True((await Manager.OpenAsync(profile.Id, Ct)).IsSuccess);
    }

    [Fact]
    public async Task OpenOtherDatabase_PointsSessionContextAndDescriptorAtIt()
    {
        _connector.Descriptor = _connector.Descriptor with { DefaultDatabase = "main" };
        var profile = _repository.Add();

        var handle = (await Manager.OpenAsync(profile.Id, "sales", Ct)).Value;

        Assert.Equal("sales", _connector.OpenedWith.Single().DatabaseOrCatalog);
        Assert.Equal("sales", handle.Context.DatabaseOrCatalog);
        Assert.Equal("sales", Assert.Single(Manager.GetActiveSessions()).Database);
        Assert.NotEqual("sales", profile.DatabaseOrCatalog);
    }

    [Fact]
    public async Task OpenOtherDatabase_SharesTheLimitOfTheConnection()
    {
        _connector.Descriptor = _connector.Descriptor with { DefaultDatabase = "main" };
        var profile = _repository.Add();
        await Manager.OpenAsync(profile.Id, Ct);
        await Manager.OpenAsync(profile.Id, "sales", Ct);

        Assert.Equal("session.limit_reached", (await Manager.OpenAsync(profile.Id, "stock", Ct)).Error!.Code);
    }

    [Theory]
    [InlineData(null, "sales")]
    [InlineData("main", " ")]
    public async Task OpenOtherDatabase_IsRefusedWhereItCannotBeChosen(string? defaultDatabase, string database)
    {
        _connector.Descriptor = _connector.Descriptor with { DefaultDatabase = defaultDatabase };
        var profile = _repository.Add();

        var result = await Manager.OpenAsync(profile.Id, database, Ct);

        Assert.Equal("session.database_not_selectable", result.Error!.Code);
        Assert.Empty(_connector.OpenedWith);
        Assert.Empty(Manager.GetActiveSessions());
    }

    [Fact]
    public async Task Open_DriverFailure_FreesTheSlot()
    {
        var profile = _repository.Add();
        _connector.OpenError = Error.Validation("driver.bad", "Bad.");
        await Manager.OpenAsync(profile.Id, Ct);
        await Manager.OpenAsync(profile.Id, Ct);
        _connector.OpenError = null;

        Assert.True((await Manager.OpenAsync(profile.Id, Ct)).IsSuccess);
    }

    [Fact]
    public async Task Close_CancelsRunningOperationsBeforeDisposing()
    {
        var profile = _repository.Add();
        var handle = (await Manager.OpenAsync(profile.Id, Ct)).Value;
        var session = (StubSession)handle.Session;
        Assert.True(handle.Lifetime.TryBeginOperation(out var operation));
        var disposedWhileRunning = -1;
        var running = Task.Run(
            async () =>
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, handle.Lifetime.Closing);
                }
                catch (OperationCanceledException)
                {
                    disposedWhileRunning = session.DisposeCount;
                }
                finally
                {
                    operation.Dispose();
                }
            },
            Ct);

        var closed = await Manager.CloseAsync(handle.Session.Descriptor.SessionId, Ct);
        await running;

        Assert.True(closed.IsSuccess);
        Assert.Equal(0, disposedWhileRunning);
        Assert.Equal(1, session.DisposeCount);
        Assert.False(Manager.TryGet(handle.Session.Descriptor.SessionId, out _));
        Assert.False(handle.Lifetime.TryBeginOperation(out _));
    }

    [Fact]
    public async Task Close_TwiceConcurrently_DisposesOnce()
    {
        var profile = _repository.Add();
        var handle = (await Manager.OpenAsync(profile.Id, Ct)).Value;
        var id = handle.Session.Descriptor.SessionId;

        var results = await Task.WhenAll(Manager.CloseAsync(id, Ct), Manager.CloseAsync(id, Ct));

        // The loser of the race may already find the session gone; what must hold is one disposal and no other failure.
        Assert.Contains(results, r => r.IsSuccess);
        Assert.All(results, r => Assert.True(r.IsSuccess || r.Error!.Code == "session.not_found"));
        Assert.Equal(1, ((StubSession)handle.Session).DisposeCount);
        Assert.Equal("session.not_found", (await Manager.CloseAsync(id, Ct)).Error!.Code);
    }

    [Fact]
    public async Task Close_DriverThrows_SessionIsStillRemoved()
    {
        _connector.ThrowOnDispose = true;
        var profile = _repository.Add();
        var handle = (await Manager.OpenAsync(profile.Id, Ct)).Value;

        var closed = await Manager.CloseAsync(handle.Session.Descriptor.SessionId, Ct);

        Assert.True(closed.IsSuccess);
        Assert.Empty(Manager.GetActiveSessions());
    }

    [Fact]
    public async Task Close_OperationIgnoringCancellation_TimesOutAndStillCloses()
    {
        var profile = _repository.Add();
        var handle = (await Manager.OpenAsync(profile.Id, Ct)).Value;
        Assert.True(handle.Lifetime.TryBeginOperation(out var stuck));

        var closed = await Manager.CloseAsync(handle.Session.Descriptor.SessionId, Ct);

        Assert.True(closed.IsSuccess);
        Assert.Equal(1, ((StubSession)handle.Session).DisposeCount);
        stuck.Dispose();
    }

    [Fact]
    public async Task Dispose_ClosesEverySession()
    {
        var profile = _repository.Add();
        var a = (await Manager.OpenAsync(profile.Id, Ct)).Value;
        var b = (await Manager.OpenAsync(profile.Id, Ct)).Value;

        await _provider.DisposeAsync();

        Assert.Equal(1, ((StubSession)a.Session).DisposeCount);
        Assert.Equal(1, ((StubSession)b.Session).DisposeCount);
    }

    [Fact]
    public async Task Open_ManyAtOnce_NeverPassesTheLimit()
    {
        var profile = _repository.Add();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _connector.BeforeOpen = _ => release.Task;

        var opening = Enumerable.Range(0, 16).Select(_ => Task.Run(() => Manager.OpenAsync(profile.Id, Ct), Ct)).ToArray();
        while (opening.Count(t => t.IsCompleted) + _connector.OpenedCount < opening.Length)
        {
            await Task.Delay(5, Ct);
        }

        release.SetResult();
        var results = await Task.WhenAll(opening);

        Assert.Equal(2, results.Count(r => r.IsSuccess));
        Assert.All(results.Where(r => r.IsFailure), r => Assert.Equal("session.limit_reached", r.Error!.Code));
        Assert.Equal(2, _connector.OpenedWith.Count);
        Assert.Equal(2, Manager.GetActiveSessions().Count);
    }

    [Fact]
    public async Task Open_CancelledOrThrowing_FreesTheSlotAndTheSecret()
    {
        var profile = _repository.Add(secret: new SecretReference("stub", SecretKeys.New()));
        for (var i = 0; i < 2; i++)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            _connector.BeforeOpen = token =>
            {
                cts.Cancel();
                return Task.Delay(Timeout.Infinite, token);
            };
            Assert.True((await Manager.OpenAsync(profile.Id, cts.Token)).IsCancelled);

            _connector.BeforeOpen = _ => throw new InvalidOperationException("driver");
            await Assert.ThrowsAsync<InvalidOperationException>(() => Manager.OpenAsync(profile.Id, Ct));
        }

        Assert.All(_secrets.Leases, l => Assert.True(l.IsDisposed));
        _connector.BeforeOpen = null;
        Assert.True((await Manager.OpenAsync(profile.Id, Ct)).IsSuccess);
        Assert.True((await Manager.OpenAsync(profile.Id, Ct)).IsSuccess);
    }

    [Fact]
    public async Task Dispose_WhileASessionOpens_ClosesTheSessionThatArrivesLate()
    {
        var profile = _repository.Add();
        var manager = Manager;
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _connector.BeforeOpen = _ =>
        {
            started.SetResult();
            return release.Task;
        };
        var opening = manager.OpenAsync(profile.Id, Ct);
        await started.Task;

        await ((IAsyncDisposable)manager).DisposeAsync();
        release.SetResult();

        Assert.True((await opening).IsCancelled);
        Assert.Equal(1, Assert.Single(_connector.Sessions).DisposeCount);
        Assert.Empty(manager.GetActiveSessions());
        Assert.True((await manager.OpenAsync(profile.Id, Ct)).IsFailure);
    }

    [Fact]
    public async Task Close_CancellingTheWait_DoesNotAbandonTheClosing()
    {
        var profile = _repository.Add();
        var handle = (await Manager.OpenAsync(profile.Id, Ct)).Value;
        var id = handle.Session.Descriptor.SessionId;
        Assert.True(handle.Lifetime.TryBeginOperation(out var operation));
        using var cts = new CancellationTokenSource();

        var closing = Manager.CloseAsync(id, cts.Token);
        await cts.CancelAsync();

        Assert.True((await closing).IsCancelled);
        Assert.False(Manager.TryGet(id, out _));
        Assert.Equal(0, ((StubSession)handle.Session).DisposeCount);

        // The second caller joins the closing that goes on.
        var second = Manager.CloseAsync(id, Ct);
        operation.Dispose();
        Assert.True((await second).IsSuccess);
        Assert.Equal(1, ((StubSession)handle.Session).DisposeCount);
    }
}
