using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Audit;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Audit;

internal sealed class AuditUseCases(AuditSettingsStore settingsStore, AuditRecorder recorder, IAuditRepository repository) : IAuditUseCases
{
    private const int MaxPage = 500;

    public async Task<Result<int>> PurgeAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.LoadAsync(cancellationToken);
        return await recorder.PurgeAsync(settings);
    }

    public async Task<Result<IReadOnlyList<AuditEventDto>>> ListAsync(AuditFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parsedOutcome = ParseOutcome(filter);
        if (parsedOutcome.IsFailure)
        {
            return parsedOutcome.Error;
        }

        var outcome = parsedOutcome.Value;
        var connection = filter.ConnectionId is { } id ? new ConnectionId(id) : (ConnectionId?)null;
        var listed = await repository.ListAsync(
            connection, outcome, filter.OperationPrefix, Math.Max(0, skip), Math.Clamp(take, 1, MaxPage), cancellationToken);
        if (listed.IsFailure)
        {
            return listed.Error;
        }

        return listed.Value.Select(ToDto).ToArray();
    }

    public async Task<Result<int>> CountAsync(AuditFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var outcome = ParseOutcome(filter);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        var connection = filter.ConnectionId is { } id ? new ConnectionId(id) : (ConnectionId?)null;
        return await repository.CountAsync(connection, outcome.Value, filter.OperationPrefix, cancellationToken);
    }

    private static Result<AuditOutcome?> ParseOutcome(AuditFilter filter)
    {
        if (string.IsNullOrEmpty(filter.Outcome))
        {
            return Result<AuditOutcome?>.Success(null);
        }

        return Enum.TryParse<AuditOutcome>(filter.Outcome, ignoreCase: false, out var parsed)
            ? Result<AuditOutcome?>.Success(parsed)
            : Error.Validation("audit.outcome_invalid", "The outcome filter is not valid.");
    }

    public async Task<Result<int>> ClearAsync(Guid? connectionId, CancellationToken cancellationToken) =>
        await repository.ClearAsync(connectionId is { } id ? new ConnectionId(id) : null, cancellationToken);

    public async Task<Result<AuditSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.LoadAsync(cancellationToken);
        return new AuditSettingsDto(settings.Enabled, settings.RetentionDays, settings.MaxEntries);
    }

    public async Task<Result<Unit>> SaveSettingsAsync(AuditSettingsDto settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var parsed = new AuditSettings(settings.Enabled, settings.RetentionDays, settings.MaxEntries);
        if (!parsed.IsValid)
        {
            return Error.Validation("audit.settings_out_of_range", "The retention or the number of events is out of range.");
        }

        var saved = await settingsStore.SaveAsync(parsed, cancellationToken);
        if (saved.IsFailure)
        {
            return saved;
        }

        await recorder.PurgeAsync(parsed);
        return Result.Success();
    }

    private static AuditEventDto ToDto(AuditEvent e) => new(
        e.Id, e.ConnectionId?.Value, e.Operation, e.Target, e.Outcome.ToString(), e.OccurredAtUtc, ReadDetails(e.DetailsJson));

    private static List<KeyValuePair<string, string>> ReadDetails(string? json)
    {
        var details = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrEmpty(json))
        {
            return details;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in document.RootElement.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null))
                {
                    details.Add(new(property.Name, property.Value.ToString()));
                }
            }
        }
        catch (JsonException)
        {
            // Unreadable details are shown as none; the event itself still counts.
        }

        return details;
    }
}
