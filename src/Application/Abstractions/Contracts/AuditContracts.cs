namespace MyDataAdministrator.Application.Contracts.Audit;

/// <summary>An audit event as shown to the user; it never has SQL text or values (ADR-MDA-016).</summary>
/// <param name="Id">Event identifier.</param>
/// <param name="ConnectionId">Connection it ran on; null once that connection is deleted.</param>
/// <param name="Operation">What was done, for example <c>query.execute</c> or <c>admin.table.drop</c>.</param>
/// <param name="Target">The object it named, when known.</param>
/// <param name="Outcome">Succeeded, Failed, Cancelled or Blocked.</param>
/// <param name="OccurredAtUtc">When it happened.</param>
/// <param name="Details">Facts kept with the event (environment, risk, hash, count), as key and value pairs.</param>
public sealed record AuditEventDto(
    Guid Id,
    Guid? ConnectionId,
    string Operation,
    string? Target,
    string Outcome,
    DateTimeOffset OccurredAtUtc,
    IReadOnlyList<KeyValuePair<string, string>> Details);

/// <summary>Filter of the audit list; every field is optional.</summary>
/// <param name="ConnectionId">Only this connection.</param>
/// <param name="Outcome">Only this outcome (Succeeded, Failed, Cancelled, Blocked).</param>
/// <param name="OperationPrefix">Only operations that start with this text, for example <c>admin.</c>.</param>
public sealed record AuditFilter(Guid? ConnectionId = null, string? Outcome = null, string? OperationPrefix = null);

/// <summary>Switch and retention of the audit trail.</summary>
/// <param name="Enabled">Whether events are recorded.</param>
/// <param name="RetentionDays">Days an event is kept.</param>
/// <param name="MaxEntries">Most events kept.</param>
public sealed record AuditSettingsDto(bool Enabled, int RetentionDays, int MaxEntries);
