using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Audit;

internal sealed class AuditUseCases(AuditSettingsStore settingsStore, AuditRecorder recorder) : IAuditUseCases
{
    public async Task<Result<int>> PurgeAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.LoadAsync(cancellationToken);
        return await recorder.PurgeAsync(settings);
    }
}
