using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>A batch of shapes of one reference system to show on the map.</summary>
/// <param name="SessionId">Session of the connection that holds the shapes.</param>
/// <param name="Srid">Their reference system.</param>
/// <param name="Shapes">Well-known binary, at most 500.</param>
public sealed record ReprojectShapesRequest(Guid SessionId, int Srid, IReadOnlyList<byte[]> Shapes);

/// <summary>Reprojects shapes to longitude and latitude on the server (RF-MDA-038, ADR-MDA-079). It only reads.</summary>
public interface IReprojectShapesUseCase
{
    /// <summary>The shapes in SRID 4326, in the order given; a shape the server returned nothing for is <c>null</c>.</summary>
    Task<Result<IReadOnlyList<byte[]?>>> ExecuteAsync(ReprojectShapesRequest request, CancellationToken cancellationToken);
}
