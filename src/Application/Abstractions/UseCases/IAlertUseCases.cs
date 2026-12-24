using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Local alerts on the metric history (RF-MDA-053, ADR-MDA-045). No e-mail and no webhook: nothing leaves the computer.</summary>
public interface IAlertUseCases
{
    /// <summary>Rules of a connection, or of all when <paramref name="connectionId"/> is <c>null</c>.</summary>
    Task<Result<IReadOnlyList<AlertRuleDto>>> ListRulesAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Creates a rule after validating it (metric, comparator, finite limit, window, at most 50 per connection).</summary>
    Task<Result<AlertRuleDto>> CreateRuleAsync(CreateAlertRuleRequest request, CancellationToken cancellationToken);

    /// <summary>Turns a rule on or off; turning it off resolves it when it was firing.</summary>
    Task<Result<Unit>> SetEnabledAsync(Guid ruleId, bool enabled, CancellationToken cancellationToken);

    /// <summary>Takes the current firing of a rule out of the status bar; the rule stays on and the history is kept.</summary>
    Task<Result<Unit>> DismissAsync(Guid ruleId, CancellationToken cancellationToken);

    /// <summary>Silences a rule for a time (it does not fire anew meanwhile); <c>null</c> removes the silence.</summary>
    Task<Result<Unit>> SilenceAsync(Guid ruleId, TimeSpan? duration, CancellationToken cancellationToken);

    /// <summary>Deletes a rule and its history.</summary>
    Task<Result<Unit>> DeleteRuleAsync(Guid ruleId, CancellationToken cancellationToken);

    /// <summary>The history of changes of state, newest first.</summary>
    Task<Result<IReadOnlyList<AlertEventDto>>> ListEventsAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Evaluates the rules of the connection of a session against the history, after a collection.</summary>
    Task<Result<int>> EvaluateAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Applies the retention to the history of alerts and refreshes the count of firing rules.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);
}
