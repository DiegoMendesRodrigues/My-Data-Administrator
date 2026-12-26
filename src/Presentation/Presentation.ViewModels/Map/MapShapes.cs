using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Map;

/// <summary>A shape on the map and the row it came from.</summary>
/// <param name="Row">The row of the result.</param>
/// <param name="Geometry">Longitude and latitude in the geographic layer; the coordinates as read in the plane one.</param>
public sealed record MapShape(ResultRowViewModel Row, Geometry Geometry);

/// <summary>Reprojects shapes of one reference system to longitude and latitude on their server.</summary>
/// <param name="srid">Reference system of the shapes.</param>
/// <param name="shapes">Well-known binary, at most 500.</param>
/// <param name="cancellationToken">Stops the request.</param>
public delegate Task<Result<IReadOnlyList<byte[]?>>> ShapeReprojector(int srid, IReadOnlyList<byte[]> shapes, CancellationToken cancellationToken);
