using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The table designer (RF-MDA-012 to 014, ADR-MDA-060).</summary>
public interface ITableDesignUseCases
{
    /// <summary>What the connection of a session offers, or <c>null</c> when it cannot create tables here.</summary>
    Task<Result<TableDesignerProfile?>> DescribeAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>The script of the designed table and the confirmation to run it. Changes nothing.</summary>
    Task<Result<SyncPreviewDto>> PreviewAsync(CreateTableRequest request, CancellationToken cancellationToken);

    /// <summary>Creates the table; without the token of the preview it only asks for confirmation.</summary>
    Task<Result<SyncResultDto>> ExecuteAsync(CreateTableRequest request, CancellationToken cancellationToken);

    /// <summary>A command of a table to open in the editor; nothing runs.</summary>
    Task<Result<string>> TemplateAsync(Guid sessionId, SqlTemplateKind kind, SchemaTable table, CancellationToken cancellationToken);
}
