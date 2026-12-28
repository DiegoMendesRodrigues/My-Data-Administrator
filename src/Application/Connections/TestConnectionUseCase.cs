using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Tests a saved profile. Connection problems are a normal outcome (<c>Succeeded = false</c>);
/// a missing profile, connector or secret is a failed result.
/// </summary>
internal sealed partial class TestConnectionUseCase(
    IConnectorRegistry connectors,
    IConnectionProfileRepository profiles,
    ICredentialSource credentials,
    IConnectionTransport transport,
    ILogger<TestConnectionUseCase> logger) : ITestConnectionUseCase
{
    public async Task<Result<ConnectionTestDto>> ExecuteAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var found = await profiles.GetAsync(new ConnectionId(connectionId), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var profile = found.Value;
        if (!connectors.TryGet(profile.ConnectorId, out var connector))
        {
            return ApplicationErrors.ConnectorUnknown(profile.ConnectorId.Value);
        }

        SecretLease? lease = null;
        try
        {
            var acquired = await credentials.AcquireAsync(profile, cancellationToken);
            if (acquired.IsFailure)
            {
                return acquired.Error;
            }

            lease = acquired.Value;

            var routed = await transport.AcquireAsync(profile, null, cancellationToken);
            if (routed.IsCancelled)
            {
                return routed.Error!;
            }

            if (routed.IsFailure)
            {
                LogTestFailed(logger, profile.Id, profile.ConnectorId.Value, routed.Error.Category, routed.Error.Code);
                return new ConnectionTestDto(false, null, null, null, routed.Error.Code, routed.Error.Message);
            }

            await using var route = routed.Value;
            var options = route.Apply(ConnectionOptions.FromProfile(profile, lease));
            var tested = await connector.ConnectionFactory.TestAsync(options, cancellationToken);

            if (tested.IsCancelled)
            {
                return tested.Error!;
            }

            if (tested.IsFailure)
            {
                LogTestFailed(logger, profile.Id, profile.ConnectorId.Value, tested.Error.Category, tested.Error.Code);
                return new ConnectionTestDto(false, null, null, null, tested.Error.Code, tested.Error.Message);
            }

            var info = tested.Value;
            LogTestSucceeded(logger, profile.Id, profile.ConnectorId.Value, (long)info.Latency.TotalMilliseconds);
            return new ConnectionTestDto(
                true, info.ServerIdentity, info.ServerVersion, (long)info.Latency.TotalMilliseconds, null, null);
        }
        finally
        {
            lease?.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Connection test of {ConnectionId} ({ConnectorId}) succeeded in {LatencyMs} ms")]
    private static partial void LogTestSucceeded(ILogger logger, ConnectionId connectionId, string connectorId, long latencyMs);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Connection test of {ConnectionId} ({ConnectorId}) failed: {Category} {ErrorCode}")]
    private static partial void LogTestFailed(
        ILogger logger, ConnectionId connectionId, string connectorId, ErrorCategory category, string errorCode);
}
