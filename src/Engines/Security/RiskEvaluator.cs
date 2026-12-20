using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Engines.Security;

/// <summary>
/// The risk policy of ADR-MDA-015. It prevents accidents; authorization stays with the database server.
/// A read-only connection never runs anything but reads (RN-MDA-003); a destructive command asks for
/// confirmation everywhere and for the target typed in production (RN-MDA-002); other changes and commands
/// that could not be classified ask for confirmation in production only.
/// </summary>
internal sealed class RiskEvaluator : IRiskEvaluator
{
    public RiskAssessment Evaluate(RiskRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var target = request.Facts.Target;
        if (request.Intent == StatementIntent.Read && request.Facts.Risk == StatementRisk.None)
        {
            return new RiskAssessment(RiskDecision.Allow, "read", target);
        }

        if (request.ReadOnly)
        {
            return new RiskAssessment(RiskDecision.Block, "read_only", target);
        }

        var production = request.Environment == EnvironmentKind.Production;
        if (request.Facts.Risk == StatementRisk.Destructive)
        {
            return new RiskAssessment(RiskDecision.Confirm, "destructive", target);
        }

        var reason = request.Intent switch
        {
            StatementIntent.Write => "write",
            StatementIntent.SchemaChange => "schema_change",
            StatementIntent.Administrative => "administrative",
            _ => "unknown",
        };

        return new RiskAssessment(production ? RiskDecision.Confirm : RiskDecision.Allow, reason, target);
    }
}
