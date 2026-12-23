using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Tests an unsaved connection (RF-MDA-002). Nothing is written: the typed password lives in a lease for the
/// duration of the test and never reaches the secret store.
/// </summary>
internal sealed partial class TestConnectionSettingsUseCase(
    IConnectorRegistry connectors,
    IConnectionProfileRepository profiles,
    ICredentialSource credentials,
    TimeProvider timeProvider,
    ILogger<TestConnectionSettingsUseCase> logger) : ITestConnectionSettingsUseCase
{
    public async Task<Result<ConnectionTestDto>> ExecuteAsync(
        CreateConnectionRequest request,
        Guid? existingId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ConnectorId)
            || !connectors.TryGet(new ConnectorId(request.ConnectorId), out var connector))
        {
            return ApplicationErrors.ConnectorUnknown(request.ConnectorId ?? string.Empty);
        }

        if (!EnumParsing.TryParseName<EnvironmentKind>(request.Environment, out var environment))
        {
            return ApplicationErrors.EnvironmentInvalid(request.Environment);
        }

        if (!EnumParsing.TryParseName<AuthenticationKind>(request.Authentication, out var authentication))
        {
            return ApplicationErrors.AuthenticationInvalid(request.Authentication);
        }

        if ((ProviderOptionRules.CheckAuthentication(connector.Descriptor, authentication, request.RequireTls)
            ?? ProviderOptionRules.CheckTls(connector.Descriptor, request.ProviderOptions, request.RequireTls)) is { } authError)
        {
            return authError;
        }

        if (ProviderOptionRules.Check(connector.Descriptor, request.ProviderOptions) is { } optionError)
        {
            return optionError;
        }

        var created = ConnectionProfile.Create(
            string.IsNullOrWhiteSpace(request.Name) ? connector.Descriptor.DisplayName : request.Name,
            new ConnectorId(connector.Descriptor.Id),
            environment,
            authentication,
            request.Endpoint,
            request.DatabaseOrCatalog,
            request.UserName,
            secret: null,
            request.ReadOnly,
            request.RequireTls,
            request.ConnectTimeoutSeconds,
            timeProvider.GetUtcNow(),
            request.Group,
            request.ProviderOptions);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var profile = created.Value;
        SecretLease? lease = null;
        try
        {
            if (!string.IsNullOrEmpty(request.SecretValue))
            {
                lease = new SecretLease(request.SecretValue.ToCharArray());
            }
            else
            {
                if (existingId is { } id && id != Guid.Empty)
                {
                    var saved = await profiles.GetAsync(new ConnectionId(id), cancellationToken);
                    if (saved.IsFailure)
                    {
                        return saved.Error;
                    }

                    if (saved.Value.Secret is { } stored)
                    {
                        profile.ReplaceSecret(stored, timeProvider.GetUtcNow());
                    }
                }

                var acquired = await credentials.AcquireAsync(profile, cancellationToken);
                if (acquired.IsFailure)
                {
                    return acquired.Error;
                }

                lease = acquired.Value;
            }

            var tested = await connector.ConnectionFactory.TestAsync(ConnectionOptions.FromProfile(profile, lease), cancellationToken);
            if (tested.IsCancelled)
            {
                return tested.Error!;
            }

            if (tested.IsFailure)
            {
                LogTestFailed(logger, profile.ConnectorId.Value, tested.Error.Category, tested.Error.Code);
                return new ConnectionTestDto(false, null, null, null, tested.Error.Code, tested.Error.Message);
            }

            var info = tested.Value;
            return new ConnectionTestDto(true, info.ServerIdentity, info.ServerVersion, (long)info.Latency.TotalMilliseconds, null, null);
        }
        finally
        {
            lease?.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Test of unsaved connection ({ConnectorId}) failed: {Category} {ErrorCode}")]
    private static partial void LogTestFailed(ILogger logger, string connectorId, ErrorCategory category, string errorCode);
}
