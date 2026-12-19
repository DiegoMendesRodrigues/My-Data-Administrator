using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Reads database metadata.</summary>
public interface IMetadataProvider
{
    /// <summary>Lists the children of an object, or the roots when <see cref="MetadataQuery.ParentId"/> is null.</summary>
    Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session,
        MetadataQuery query,
        CancellationToken cancellationToken);

    /// <summary>Generates the create script of an object.</summary>
    Task<Result<string>> GetCreateScriptAsync(
        IDatabaseSession session,
        string objectId,
        CancellationToken cancellationToken);
}

/// <summary>A paged metadata request.</summary>
/// <param name="ParentId">Parent object, or null for roots.</param>
/// <param name="Kind">Only objects of this kind, if set.</param>
/// <param name="SearchText">Name filter, if set.</param>
/// <param name="PageSize">Maximum number of objects to return.</param>
/// <param name="ContinuationToken">Token of the next page, from a previous call.</param>
public sealed record MetadataQuery(
    string? ParentId,
    DatabaseObjectKind? Kind,
    string? SearchText,
    int PageSize,
    string? ContinuationToken);

/// <summary>Maps provider types and values.</summary>
public interface ITypeMapper
{
    /// <summary>Type name to show to the user.</summary>
    string GetDisplayType(Type providerType, string? nativeType);

    /// <summary>Converts a provider value to <paramref name="targetType"/>.</summary>
    bool TryConvertFromProvider(object? value, Type targetType, out object? converted);
}

/// <summary>Declares what a connector supports for a given connection.</summary>
public interface ICapabilityProvider
{
    /// <summary>The capability manifest for <paramref name="context"/>.</summary>
    CapabilityManifest GetManifest(ConnectionContext context);
}
