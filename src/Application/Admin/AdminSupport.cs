using MyDataAdministrator.Application.Abstractions.Connectors;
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
        AdminActionKind.DropView or AdminActionKind.DropObject => CapabilityKeys.AdminObjectDrop,
        AdminActionKind.CreateIndex => CapabilityKeys.AdminIndexCreate,
        AdminActionKind.CreateSequence or AdminActionKind.AlterSequence => CapabilityKeys.AdminSequenceWrite,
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
        // Vacuum and the refresh of a materialized view have no capability key: the provider of the connector says so.
        if (request.Kind == AdminActionKind.RefreshMaterializedView)
        {
            if (!handle.Connector.AdminActions.SupportsMaterializedViewRefresh)
            {
                return ApplicationErrors.CapabilityUnsupported("admin.view.refresh");
            }
        }
        else if (request.Kind is AdminActionKind.VacuumTable or AdminActionKind.VacuumDatabase)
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

        var provider = handle.Connector.AdminActions;
        Result<AdminScript> built;
        if (provider.BuildTargetLookup(request) is { } lookup)
        {
            if (lookup.IsFailure)
            {
                return lookup.Error!;
            }

            var resolved = await ResolveTargetAsync(handle, lookup.Value, cancellationToken);
            if (resolved.IsFailure)
            {
                return resolved.IsCancelled ? Result<(AdminScript, RiskAssessment, bool)>.Cancelled() : resolved.Error!;
            }

            built = provider.Build(request, resolved.Value);
        }
        else
        {
            built = provider.Build(request);
        }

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

    private static readonly Error TargetNotFound = Error.NotFound("admin.target_not_found", "The object no longer exists.");

    private static readonly Error TargetAmbiguous = Error.Conflict("admin.target_ambiguous", "The routine is overloaded.");

    // One row, one text, no control characters: anything else is not a name the server gave for one object.
    private static async Task<Result<string>> ResolveTargetAsync(SessionHandle handle, DatabaseCommand lookup, CancellationToken cancellationToken)
    {
        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, lookup, null, linked.Token);
                if (run.IsFailure)
                {
                    return run.IsCancelled ? Result<string>.Cancelled() : run.Error!;
                }

                var values = new List<object?>();
                if (run.Value.ResultSets.Count > 0)
                {
                    await foreach (var row in run.Value.ResultSets[0].Rows.WithCancellation(linked.Token))
                    {
                        values.Add(row.Count == 1 ? row[0] : null);
                        if (values.Count > 1)
                        {
                            break;
                        }
                    }
                }

                if (values.Count > 1)
                {
                    return TargetAmbiguous;
                }

                return values is [string text] && text.Length is > 0 and <= 4_000 && !text.Any(char.IsControl) ? text : TargetNotFound;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<string>.Cancelled();
            }
        }
    }
}
