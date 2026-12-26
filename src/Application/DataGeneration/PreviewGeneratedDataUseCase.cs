using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.DataGeneration;

/// <summary>
/// The plan of a batch and the first rows of each table (RF-MDA-036, ADR-MDA-077). It only reads; a key that does not exist yet
/// shows the table it will come from.
/// </summary>
internal sealed class PreviewGeneratedDataUseCase(
    ISessionManager sessions,
    GenerationAnalysis analysis,
    IRowGeneratorFactory generators) : IPreviewGeneratedDataUseCase
{
    public async Task<Result<GenerationPreviewDto>> ExecuteAsync(
        GenerationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = GenerationAnalysis.Session(sessions, request);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var handle = found.Value;
        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                return await RunAsync(handle, request, progress, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<GenerationPreviewDto>.Cancelled();
            }
        }
    }

    private async Task<Result<GenerationPreviewDto>> RunAsync(
        SessionHandle handle, GenerationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var analysed = await analysis.AnalyseAsync(handle, request, progress, cancellationToken);
        if (analysed.IsFailure)
        {
            return analysed.IsCancelled ? Result<GenerationPreviewDto>.Cancelled() : analysed.Error!;
        }

        var context = analysed.Value;
        var previews = new List<GenerationPreviewTable>();
        foreach (var plan in context.Plan.Tables.Where(t => t.Blocked is null))
        {
            var prepared = await analysis.PrepareAsync(handle, context, plan, request.Seed, cancellationToken);
            if (prepared.IsFailure)
            {
                return prepared.IsCancelled ? Result<GenerationPreviewDto>.Cancelled() : prepared.Error!;
            }

            var table = prepared.Value;
            var generator = generators.Create(table.Recipe);
            var step = context.Plan.Steps.First(s => s.Table == plan.Key);
            for (var i = 0; i < table.Schema.ForeignKeys.Count; i++)
            {
                var foreignKey = table.Schema.ForeignKeys[i];
                var parent = SchemaOrder.Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable);
                generator.SetEmpty(i, step.EmptyReferences.Contains(i));
                if (context.Counts.GetValueOrDefault(parent) > 0)
                {
                    var keys = await analysis.ReferenceKeysAsync(handle, context, foreignKey, cancellationToken);
                    if (keys.IsFailure)
                    {
                        return keys.IsCancelled ? Result<GenerationPreviewDto>.Cancelled() : keys.Error!;
                    }

                    generator.SetKeys(i, keys.Value);
                }
            }

            var rows = new List<IReadOnlyList<string?>>();
            var wanted = Math.Min(step.Rows, GenerationLimits.PreviewRows);
            for (var r = 0; r < wanted && generator.Next() is { } row; r++)
            {
                rows.Add([.. row.Select(v => v is null ? null : TransferValues.Text(v))]);
            }

            previews.Add(new GenerationPreviewTable(plan.Key, table.Written, rows));
        }

        return new GenerationPreviewDto(context.Plan, previews);
    }
}
