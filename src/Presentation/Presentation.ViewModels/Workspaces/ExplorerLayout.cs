using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>How the explorer lays out the objects of a connector (ADR-MDA-070).</summary>
/// <param name="HasSchemas">Whether schemas go inside an "Esquemas" folder.</param>
/// <param name="Folders">Folders shown even when empty.</param>
public sealed record ExplorerLayout(bool HasSchemas, IReadOnlyList<SchemaFolder> Folders)
{
    /// <summary>No schemas folder and no empty folders.</summary>
    public static ExplorerLayout Default { get; } = new(false, []);
}
