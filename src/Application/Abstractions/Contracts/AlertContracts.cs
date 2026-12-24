namespace MyDataAdministrator.Application.Contracts.Monitoring;

/// <summary>An alert rule as the interface shows it.</summary>
/// <param name="Id">Rule id.</param>
/// <param name="ConnectionId">The connection.</param>
/// <param name="Metric">Metric name.</param>
/// <param name="Comparator"><c>gt</c> or <c>lt</c>.</param>
/// <param name="Threshold">The limit.</param>
/// <param name="WindowSeconds">How long the condition must hold.</param>
/// <param name="Enabled">Whether it is evaluated.</param>
/// <param name="Firing">Whether it is firing.</param>
/// <param name="SilencedUntilUtc">Silenced until, when in the future.</param>
/// <param name="Dismissed">Whether the user dismissed the current firing.</param>
public sealed record AlertRuleDto(Guid Id, Guid ConnectionId, string Metric, string Comparator, double Threshold, int WindowSeconds, bool Enabled, bool Firing, DateTimeOffset? SilencedUntilUtc, bool Dismissed = false);

/// <summary>A change of state of a rule.</summary>
/// <param name="RuleId">The rule.</param>
/// <param name="ConnectionId">The connection.</param>
/// <param name="Metric">The metric.</param>
/// <param name="State"><c>fired</c> or <c>resolved</c>.</param>
/// <param name="Value">The value that decided it.</param>
/// <param name="AtUtc">When.</param>
public sealed record AlertEventDto(Guid RuleId, Guid ConnectionId, string Metric, string State, double Value, DateTimeOffset AtUtc);

/// <summary>Creates a rule.</summary>
/// <param name="ConnectionId">The connection to watch.</param>
/// <param name="Metric">Metric name (see <see cref="MetricNames"/>, except the cumulative total).</param>
/// <param name="Comparator"><c>gt</c> or <c>lt</c>.</param>
/// <param name="Threshold">The limit.</param>
/// <param name="WindowSeconds">How long the condition must hold, 0 to 86400.</param>
public sealed record CreateAlertRuleRequest(Guid ConnectionId, string Metric, string Comparator, double Threshold, int WindowSeconds);

/// <summary>Number of rules firing now; the status bar reads it without touching the database.</summary>
public sealed class AlertSignal
{
    private int _firing;

    /// <summary>How many rules are firing.</summary>
    public int Firing => Volatile.Read(ref _firing);

    /// <summary>Sets the count.</summary>
    /// <param name="firing">The new count.</param>
    public void Set(int firing) => Volatile.Write(ref _firing, firing);
}
