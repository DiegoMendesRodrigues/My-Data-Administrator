using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>Sizes shared by the three renderers of the ER diagram (screen, SVG and PDF), so the three draw the same picture (ADR-MDA-005).</summary>
public static class ErMetrics
{
    /// <summary>Font size of the text, in diagram units (1 unit = 1 px at zoom 100%).</summary>
    public const double FontSize = 12;

    /// <summary>Width of a character of the monospace font (0.6 em).</summary>
    public const double CharWidth = 7.2;

    /// <summary>Height of the title of a box.</summary>
    public const double HeaderHeight = 26;

    /// <summary>Height of a column row.</summary>
    public const double RowHeight = 18;

    /// <summary>Horizontal padding inside a box.</summary>
    public const double Padding = 8;

    /// <summary>Gap between two layers.</summary>
    public const double LayerGap = 90;

    /// <summary>Gap between two boxes of a layer.</summary>
    public const double BoxGap = 28;

    /// <summary>Border around the whole drawing.</summary>
    public const double Margin = 24;

    /// <summary>Most column rows a box shows; the rest is summarised in one line.</summary>
    public const int MaxRows = 30;
}

/// <summary>A column row of a box.</summary>
/// <param name="Text">Text shown: key marks, name and type.</param>
/// <param name="IsKey">Whether the column is part of the primary key.</param>
/// <param name="IsForeignKey">Whether the column is part of a foreign key.</param>
public sealed record ErRow(string Text, bool IsKey, bool IsForeignKey);

/// <summary>A table box with its absolute position.</summary>
/// <param name="Id">Key of the table (<c>schema.name</c>, or the name when there is no schema).</param>
/// <param name="Title">Title shown.</param>
/// <param name="Rows">Rows shown.</param>
/// <param name="X">Left edge.</param>
/// <param name="Y">Top edge.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
public sealed record ErBox(string Id, string Title, IReadOnlyList<ErRow> Rows, double X, double Y, double Width, double Height);

/// <summary>A line segment.</summary>
/// <param name="X1">Start X.</param>
/// <param name="Y1">Start Y.</param>
/// <param name="X2">End X.</param>
/// <param name="Y2">End Y.</param>
public sealed record ErLine(double X1, double Y1, double X2, double Y2);

/// <summary>A circle (the "optional" mark of a foreign key that accepts NULL).</summary>
/// <param name="X">Centre X.</param>
/// <param name="Y">Centre Y.</param>
/// <param name="Radius">Radius.</param>
public sealed record ErCircle(double X, double Y, double Radius);

/// <summary>A relationship drawn in Crow's Foot notation: many at the child, one at the parent.</summary>
/// <param name="ChildId">Table that owns the foreign key.</param>
/// <param name="ParentId">Referenced table.</param>
/// <param name="Lines">Path segments and the markers of both ends.</param>
/// <param name="Circle">Optional mark at the child end, or <c>null</c> when the foreign key is mandatory.</param>
public sealed record ErEdge(string ChildId, string ParentId, IReadOnlyList<ErLine> Lines, ErCircle? Circle);

/// <summary>The diagram laid out, ready to draw: boxes, relationships and the size of the drawing.</summary>
/// <param name="Boxes">Boxes.</param>
/// <param name="Edges">Relationships.</param>
/// <param name="Width">Width of the drawing, margins included.</param>
/// <param name="Height">Height of the drawing, margins included.</param>
public sealed record ErDiagramModel(IReadOnlyList<ErBox> Boxes, IReadOnlyList<ErEdge> Edges, double Width, double Height);

/// <summary>Lays out and exports the ER diagram of a snapshot (RF-MDA-040, ADR-MDA-005).</summary>
public interface IErDiagramService
{
    /// <summary>Lays out the tables in layers (referenced tables to the left) and routes the relationships.</summary>
    ErDiagramModel Layout(SchemaSnapshot snapshot);

    /// <summary>The diagram as an SVG document.</summary>
    string ToSvg(ErDiagramModel diagram);

    /// <summary>The diagram as a one-page vector PDF.</summary>
    byte[] ToPdf(ErDiagramModel diagram);

    /// <summary>Key of a table, as <see cref="ErBox.Id"/> uses it.</summary>
    string KeyOf(SchemaTable table);
}
