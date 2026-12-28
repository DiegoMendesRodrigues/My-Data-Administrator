using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Connectivity;

internal sealed class StubConnector(string id) : IDatabaseConnector, IConnectionFactory, ICapabilityProvider
{
    public List<StubSession> Sessions { get; } = [];

    public List<ConnectionOptions> OpenedWith { get; } = [];

    /// <summary>Openings that reached the driver; safe to read while others arrive.</summary>
    public int OpenedCount
    {
        get
        {
            lock (Sessions)
            {
                return OpenedWith.Count;
            }
        }
    }

    public Error? OpenError { get; set; }

    public bool ThrowOnDispose { get; set; }

    /// <summary>What a slow or broken driver does before the session exists.</summary>
    public Func<CancellationToken, Task>? BeforeOpen { get; set; }

    public ConnectorDescriptor Descriptor { get; set; } = new(id, id.ToUpperInvariant(), "Test", "1.0", ["windows", "linux"], ["None"]);

    public IConnectionFactory ConnectionFactory => this;

    public IMetadataProvider MetadataProvider => throw new NotSupportedException();

    public IQueryExecutor QueryExecutor => throw new NotSupportedException();

    public IDataBrowseProvider DataBrowser => throw new NotSupportedException();
    public IDataEditProvider DataEditor => throw new NotSupportedException();

    public IAdminActionProvider AdminActions => throw new NotSupportedException();
    public ISchemaReader SchemaReader => throw new NotSupportedException();
    public IStreamingQueryExecutor StreamingExecutor => throw new NotSupportedException();
    public ISqlLiteralFormatter LiteralFormatter => throw new NotSupportedException();

    public ICapabilityProvider CapabilityProvider => this;

    public CapabilityManifest GetManifest(ConnectionContext context) =>
        new(id, "1.0", null, [new CapabilityDescriptor(CapabilityKeys.QueryExecute, CapabilityState.Complete)]);

    public Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options) => new TunnelTarget.Forward("db.internal", 5432);

    public Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<Result<ConnectionTestInfo>>(new ConnectionTestInfo("stub", "1", TimeSpan.Zero));

    public async Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        lock (Sessions)
        {
            OpenedWith.Add(options);
        }

        if (BeforeOpen is not null)
        {
            await BeforeOpen(cancellationToken);
        }

        if (OpenError is not null)
        {
            return OpenError;
        }

        var session = new StubSession(
            new SessionDescriptor(SessionId.New(), options.ConnectionId, new ConnectorId(id), "stub", "1", DateTimeOffset.UnixEpoch, SessionState.Open),
            ThrowOnDispose);
        lock (Sessions)
        {
            Sessions.Add(session);
        }

        return session;
    }
}

internal sealed class StubSession(SessionDescriptor descriptor, bool throwOnDispose) : IDatabaseSession
{
    public int DisposeCount { get; private set; }

    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen => DisposeCount == 0;

    public bool InTransaction => false;

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    public ValueTask DisposeAsync()
    {
        DisposeCount++;
        return throwOnDispose ? throw new InvalidOperationException("driver failure") : ValueTask.CompletedTask;
    }
}

internal sealed class StubRepository : IConnectionProfileRepository
{
    public Dictionary<ConnectionId, ConnectionProfile> Profiles { get; } = [];

    public ConnectionProfile Add(string connectorId = "stub", SecretReference? secret = null)
    {
        var profile = ConnectionProfile.Create(
            "Test", new ConnectorId(connectorId), EnvironmentKind.Local, secret is null ? AuthenticationKind.None : AuthenticationKind.UsernamePassword,
            "endpoint", null, secret is null ? null : "user", secret, readOnly: false, requireTls: false, 15, DateTimeOffset.UnixEpoch).Value;
        Profiles[profile.Id] = profile;
        return profile;
    }

    public Task<Result<ConnectionProfile>> GetAsync(ConnectionId id, CancellationToken cancellationToken) =>
        Task.FromResult<Result<ConnectionProfile>>(Profiles.TryGetValue(id, out var profile)
            ? profile
            : Error.NotFound("connection.not_found", "Not found."));

    public Task<Result<IReadOnlyList<ConnectionProfile>>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<ConnectionProfile>>>(Profiles.Values.ToArray());

    public Task<Result<Unit>> UpdateAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        Profiles[profile.Id] = profile;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> DeleteAsync(ConnectionId id, CancellationToken cancellationToken) =>
        Task.FromResult(Profiles.Remove(id) ? Result.Success() : Result.Failure(Error.NotFound("connection.not_found", "Not found.")));

    public Task<Result<Unit>> AddAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        Profiles[profile.Id] = profile;
        return Task.FromResult(Result.Success());
    }
}

internal sealed class NoTunnels : ITunnelFactory
{
    public Task<Result<ISshTunnel>> OpenAsync(SshTunnelRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<SshHostKey>> ProbeHostKeyAsync(SshServer server, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class StubSecretStore : ISecretStore
{
    public List<SecretLease> Leases { get; } = [];

    public Error? AcquireError { get; set; }

    public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SecretReference>>(new SecretReference("stub", SecretKeys.New()));

    public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        if (AcquireError is not null)
        {
            return Task.FromResult<Result<SecretLease>>(AcquireError);
        }

        var lease = new SecretLease("s3cr3t".ToCharArray());
        Leases.Add(lease);
        return Task.FromResult<Result<SecretLease>>(lease);
    }

    public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());
}
