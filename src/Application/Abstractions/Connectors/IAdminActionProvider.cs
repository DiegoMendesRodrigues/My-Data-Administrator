using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Generates the script of an administrative action for one dialect (ADR-MDA-020). The script is plain text with every
/// identifier quoted by the dialect; names and types are validated here, so nothing the user typed reaches the text raw.
/// </summary>
public interface IAdminActionProvider
{
    /// <summary>Builds the script; fails with a validation error for a bad name or type, or an unsupported action.</summary>
    Result<AdminScript> Build(AdminActionRequest request);
}
