using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Map;

/// <summary>Reprojection through the session of a workspace.</summary>
internal static class MapReprojection
{
    public static ShapeReprojector For(SessionWorkspaceViewModel owner) => (srid, shapes, cancellationToken) =>
    {
        var request = new ReprojectShapesRequest(owner.Session.SessionId.Value, srid, shapes);
        return owner.UseCases.RunAsync<IReprojectShapesUseCase, Result<IReadOnlyList<byte[]?>>>(uc => uc.ExecuteAsync(request, cancellationToken));
    };
}
