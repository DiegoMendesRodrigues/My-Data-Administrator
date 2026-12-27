using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;

namespace MyDataAdministrator.Application.Admin;

/// <summary>What the preview and the execution share: the script, its risk and the capability of the action (ADR-MDA-020).</summary>
internal static class AdminSupport
{
    /// <summary>The capability that governs each action.</summary>
    public static string CapabilityOf(AdminActionKind kind) => kind switch
    {
        AdminActionKind.CreateTable => CapabilityKeys.AdminTableCreate,
        AdminActionKind.RenameTable => CapabilityKeys.AdminTableRename,
        AdminActionKind.TruncateTable => CapabilityKeys.AdminTableTruncate,
        AdminActionKind.DropTable => CapabilityKeys.AdminTableDrop,
        AdminActionKind.CreateSchema => CapabilityKeys.AdminSchemaCreate,
        AdminActionKind.DropSchema => CapabilityKeys.AdminSchemaDrop,
        AdminActionKind.DropView => CapabilityKeys.AdminObjectDrop,
        AdminActionKind.CreateIndex => CapabilityKeys.AdminIndexCreate,
        _ => CapabilityKeys.AdminIndexDrop,
    };

    /// <summary>Canonical hash of the script the user sees.</summary>
    public static string HashOf(string script) => TextHash.Sha256(script);

    /// <summary>
    /// Builds the script and the assessment: the connector's script is checked against the capability, the object (an index
    /// needs real columns) and the SQL engine, whose finding can only raise the risk (defense in depth).
    /// </summary>
    public static async Task<Result<(AdminScript Script, RiskAssessment Assessment, bool Destructive)>> PrepareAsync(
        SessionHandle handle,
        AdminActionRequest request,
        IStatementClassifier classifier,
        IStatementRiskAnalyzer analyzer,
        IRiskEvaluator evaluator,
        CancellationToken cancellationToken)
    {
        // Vacuum has no capability key: the provider of the connector says whether it has one.
        if (request.Kind is AdminActionKind.VacuumTable or AdminActionKind.VacuumDatabase)
        {
            var supported = request.Kind == AdminActionKind.VacuumTable
                ? handle.Connector.AdminActions.SupportsVacuumTable
                : handle.Connector.AdminActions.SupportsVacuumDatabase;
            if (!supported)
            {
                return ApplicationErrors.CapabilityUnsupported("admin.vacuum");
            }
        }
        else if (!handle.Capabilities.GetState(CapabilityOf(request.Kind)).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityOf(request.Kind));
        }

        if (request.Kind == AdminActionKind.CreateIndex)
        {
            var columns = await BrowseTableDataUseCase.LoadColumnsAsync(handle, request.TargetObjectId, null, cancellationToken);
            if (columns.IsFailure)
            {
                return columns.IsCancelled ? Result<(AdminScript, RiskAssessment, bool)>.Cancelled() : columns.Error!;
            }

            if (request.IndexColumns is null || request.IndexColumns.Any(c => !columns.Value.Any(x => x.Name == c)))
            {
                return Error.Validation("admin.columns_invalid", "An index column does not exist in the table.");
            }
        }

        var built = handle.Connector.AdminActions.Build(request);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var script = built.Value;
        var connectorId = handle.Context.ConnectorId.Value;
        if (classifier.Classify(connectorId, script.Text) == StatementIntent.Read)
        {
            return Error.Validation("admin.script_inconsistent", "The generated script is not a change; it was not run.");
        }

        var facts = analyzer.Analyze(connectorId, script.Text);
        var destructive = script.Destructive || facts.Risk == StatementRisk.Destructive;
        var assessment = evaluator.Evaluate(new RiskRequest(
            StatementIntent.SchemaChange,
            new SqlRiskFacts(destructive ? StatementRisk.Destructive : StatementRisk.None, script.Target),
            handle.Context.Environment,
            handle.Context.ReadOnly));
        return (script, assessment, destructive);
    }
}
