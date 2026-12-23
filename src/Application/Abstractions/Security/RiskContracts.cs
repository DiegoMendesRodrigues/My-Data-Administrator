using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Security;

/// <summary>What the Security Engine decided for a command (ADR-MDA-015).</summary>
public enum RiskDecision
{
    /// <summary>Runs without asking.</summary>
    Allow,

    /// <summary>Runs after the user confirms.</summary>
    Confirm,

    /// <summary>Never runs.</summary>
    Block,
}

/// <summary>Kind of danger the text of a command shows, beyond what it intends to do.</summary>
public enum StatementRisk
{
    /// <summary>Nothing beyond its intent.</summary>
    None,

    /// <summary>Removes data or objects: DROP, TRUNCATE, DELETE or UPDATE without WHERE, ALTER ... DROP.</summary>
    Destructive,
}

/// <summary>What the SQL engine found in a command's text.</summary>
/// <param name="Risk">Danger shown by the text.</param>
/// <param name="Target">The table or object the dangerous statement names, when the text shows it (upper-cased).</param>
public sealed record SqlRiskFacts(StatementRisk Risk, string? Target);

/// <summary>Finds the danger in a command's text, per dialect (implemented by the SQL engine).</summary>
public interface IStatementRiskAnalyzer
{
    /// <summary>Analyzes <paramref name="commandText"/> for the given connector.</summary>
    SqlRiskFacts Analyze(string connectorId, string commandText);
}

/// <summary>Everything the policy looks at.</summary>
/// <param name="Intent">What the command intends to do.</param>
/// <param name="Facts">What its text shows.</param>
/// <param name="Environment">Environment of the connection.</param>
/// <param name="ReadOnly">Whether the connection is read-only.</param>
public sealed record RiskRequest(StatementIntent Intent, SqlRiskFacts Facts, EnvironmentKind Environment, bool ReadOnly);

/// <summary>The policy's answer.</summary>
/// <param name="Decision">What to do.</param>
/// <param name="Reason">Short code of the rule that applied (for logs and the interface).</param>
/// <param name="Target">The target to show and to type, when known.</param>
public sealed record RiskAssessment(RiskDecision Decision, string Reason, string? Target);

/// <summary>The risk policy (implemented by the Security Engine).</summary>
public interface IRiskEvaluator
{
    /// <summary>Applies the policy to a command.</summary>
    RiskAssessment Evaluate(RiskRequest request);
}

/// <summary>A single-use permission to run the command that was asked about.</summary>
/// <param name="Token">The opaque token.</param>
/// <param name="ExpiresAtUtc">When it stops being valid.</param>
public sealed record ConfirmationTicket(string Token, DateTimeOffset ExpiresAtUtc);

/// <summary>Issues and redeems confirmation tokens, bound to a session and to the exact command text.</summary>
public interface IConfirmationTokens
{
    /// <summary>Issues a token for this session and text hash.</summary>
    ConfirmationTicket Issue(Guid sessionId, string sqlHash);

    /// <summary>Redeems a token: true once, only for the same session and text hash, and only before it expires.</summary>
    /// <param name="token">The token.</param>
    /// <param name="sessionId">Session it was issued for.</param>
    /// <param name="sqlHash">Hash of what will run.</param>
    /// <param name="presentedAt">When the confirmation arrived, for a command that takes long to rebuild what it hashes; null is now.</param>
    bool TryConsume(string token, Guid sessionId, string sqlHash, DateTimeOffset? presentedAt = null);
}
