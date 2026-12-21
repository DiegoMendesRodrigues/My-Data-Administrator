using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Modeling;

/// <summary>Lays out and exports the ER diagram (RF-MDA-040, ADR-MDA-005).</summary>
internal sealed class ErDiagramService : IErDiagramService
{
    public ErDiagramModel Layout(SchemaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return ErLayout.Compute(snapshot);
    }

    public string ToSvg(ErDiagramModel diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        return ErExport.ToSvg(diagram);
    }

    public byte[] ToPdf(ErDiagramModel diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        return ErExport.ToPdf(diagram);
    }

    public string KeyOf(SchemaTable table) => ErLayout.KeyOf(table);
}
