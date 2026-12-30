using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.TableDesigner;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>What the menu of a table of the explorer does with its structure (ADR-MDA-062).</summary>
public sealed partial class SessionWorkspaceViewModel
{
    /// <summary>The schema node that lists a table.</summary>
    internal MetadataNodeViewModel? SchemaOf(MetadataNodeViewModel table) => FindParent(table);

    /// <summary>Opens the data of a table and asks where to export it.</summary>
    public async Task ExportTableAsync(MetadataNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var browser = await OpenTableAsync(node);
        if (browser.Grid.Export?.ExportCommand is { } export && export.CanExecute(null))
        {
            await export.ExecuteAsync(null);
        }
    }

    /// <summary>The window that imports a file, with <paramref name="table"/> already chosen when given.</summary>
    public ImportWizardViewModel ImportWizard(MetadataNodeViewModel? table = null) => new(this, table?.Object.Id);

    /// <summary>The window that writes fictitious rows, opened on a table or on none.</summary>
    public GenerateDataViewModel GenerateData(MetadataNodeViewModel? table = null) => new(this, table?.Object.Schema, table?.Object.Name);

    /// <summary>The structure of a table of the explorer, or <c>null</c> with the reason in the status of the editor.</summary>
    internal async Task<SchemaTable?> ReadTableAsync(MetadataNodeViewModel node)
    {
        var session = Session.SessionId.Value;
        var schema = node.Object.Schema;
        var snapshot = await _useCases.RunAsync<IReadSchemaUseCase, Result<SchemaSnapshot>>(u => u.ExecuteAsync(session, schema, CancellationToken.None));
        if (snapshot.IsFailure)
        {
            ActiveTab.Status = ErrorTexts.Describe(snapshot.Error!.Code, snapshot.Error.Message);
            return null;
        }

        var table = snapshot.Value.Tables.FirstOrDefault(t => t.Name == node.Object.Name && (schema is null || t.Schema is null || t.Schema == schema));
        if (table is null)
        {
            ActiveTab.Status = Strings.TableNotRead;
        }

        return table;
    }

    /// <summary>Writes a command of the table in a new editor tab, without running it; <c>null</c> asks for the DDL.</summary>
    public async Task GenerateSqlAsync(MetadataNodeViewModel node, SqlTemplateKind? kind)
    {
        ArgumentNullException.ThrowIfNull(node);
        var session = Session.SessionId.Value;
        Result<string> text;
        if (kind is { } template)
        {
            if (await ReadTableAsync(node) is not { } table)
            {
                return;
            }

            text = await _useCases.RunAsync<ITableDesignUseCases, Result<string>>(u => u.TemplateAsync(session, template, table, CancellationToken.None));
        }
        else
        {
            var id = node.Object.Id;
            text = await _useCases.RunAsync<IGetCreateScriptUseCase, Result<string>>(u => u.ExecuteAsync(session, id, CancellationToken.None));
        }

        if (text.IsFailure)
        {
            ActiveTab.Status = text.Error!.Code == "sql.template_unsupported"
                ? Strings.TemplateUnsupported
                : ErrorTexts.Describe(text.Error.Code, text.Error.Message);
            return;
        }

        OpenInNewTab(text.Value + "\n");
    }

    /// <summary>The designer of a table that exists.</summary>
    internal TableDesignerViewModel? DesignTable(MetadataNodeViewModel table) =>
        SchemaOf(table) is var schema && (schema is not null || Objects.Contains(table))
            ? new TableDesignerViewModel(_useCases, _host, this, schema, table) : null;

    /// <summary>The window that copies <paramref name="source"/> to a new table of the same schema.</summary>
    internal async Task<PasteTableViewModel?> PrepareCopyAsync(MetadataNodeViewModel source)
    {
        var schema = SchemaOf(source);
        if ((schema is null && !Objects.Contains(source)) || await ReadTableAsync(source) is not { } structure)
        {
            return null;
        }

        return new PasteTableViewModel(_useCases, this, schema, structure);
    }
}
