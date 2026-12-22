using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Applies the kind and the search text of a metadata query to objects that were already loaded.</summary>
public static class MetadataFilter
{
    /// <summary>The objects of the kind asked for whose name contains the search text, ignoring case.</summary>
    public static Result<IReadOnlyList<DatabaseObject>> Apply(IEnumerable<DatabaseObject> objects, MetadataQuery query)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(query);
        if (query.Kind is { } kind)
        {
            objects = objects.Where(o => o.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            objects = objects.Where(o => o.Name.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase));
        }

        return Result<IReadOnlyList<DatabaseObject>>.Success([.. objects]);
    }
}
