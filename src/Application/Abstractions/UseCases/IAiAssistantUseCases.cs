using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>
/// The only way to an AI server (ADR-MDA-049): a preview of the exact text, then sending what was approved. Nothing
/// here runs a command.
/// </summary>
public interface IAiAssistantUseCases
{
    /// <summary>Builds the context and returns exactly what would be sent.</summary>
    Task<Result<AiPreviewDto>> PrepareAsync(AiContextRequest request, CancellationToken cancellationToken);

    /// <summary>Authorizes a remote provider.</summary>
    Task<Result<Unit>> GrantConsentAsync(Guid providerId, CancellationToken cancellationToken);

    /// <summary>Sends the approved messages and returns the answer.</summary>
    Task<Result<AiAnswerDto>> SendAsync(AiSendRequest request, IAiTextSink? sink, CancellationToken cancellationToken);
}
