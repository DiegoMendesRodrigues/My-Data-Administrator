using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Shows the script an administrative action would run, without running it (RF-MDA-014).</summary>
public interface IPreviewAdminActionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<AdminPreviewDto>> ExecuteAsync(AdminActionRequest request, CancellationToken cancellationToken);
}

/// <summary>Runs an administrative action the user confirmed (ADR-MDA-020).</summary>
public interface IExecuteAdminActionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<AdminResultDto>> ExecuteAsync(AdminActionRequest request, CancellationToken cancellationToken);
}

/// <summary>Reads the current settings of a sequence, to fill the form that alters it. Changes nothing.</summary>
public interface IReadSequenceUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<SequenceSpec>> ExecuteAsync(Guid sessionId, string objectId, CancellationToken cancellationToken);
}
