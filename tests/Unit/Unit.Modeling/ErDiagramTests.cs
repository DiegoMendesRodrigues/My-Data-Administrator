using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.Modeling;

namespace MyDataAdministrator.UnitTests.Modeling;

/// <summary>Layout, SVG and PDF of the ER diagram (RF-MDA-040, ADR-MDA-005).</summary>
public sealed class ErDiagramTests
{
    private readonly ErDiagramService _service = new();

    private static SchemaTable Table(string name, string[]? parents = null, bool nullable = false, string? schema = null)
    {
        var columns = new List<SchemaColumn> { new("id", "integer", null, null, null, null, false, null, true) };
        var fks = new List<SchemaForeignKey>();
        foreach (var parent in parents ?? [])
        {
            columns.Add(new SchemaColumn(parent + "_id", "integer", null, null, null, null, nullable, null, false));
            fks.Add(new SchemaForeignKey(null, [parent + "_id"], schema, parent, ["id"], "NO ACTION", "NO ACTION"));
        }

        return new SchemaTable(schema, name, columns, new SchemaKey(null, ["id"]), [], fks, [], []);
    }

    private static SchemaSnapshot Snapshot(params SchemaTable[] tables) => new("sqlite", null, "db", tables, []);

    [Fact]
    public void ReferencedTables_GoToTheLeftOfTheTablesThatReferenceThem()
    {
        var model = _service.Layout(Snapshot(Table("order_item", ["order", "product"]), Table("order", ["customer"]), Table("customer"), Table("product")));

        double X(string id) => model.Boxes.Single(b => b.Id == id).X;
        Assert.True(X("customer") < X("order"));
        Assert.True(X("order") < X("order_item"));
        Assert.True(X("product") < X("order_item"));
        Assert.Equal(3, model.Edges.Count);
        Assert.All(model.Boxes, b => Assert.True(b.X + b.Width <= model.Width && b.Y + b.Height <= model.Height));
    }

    [Fact]
    public void BoxesOfTheSameLayerNeverOverlap()
    {
        var model = _service.Layout(Snapshot(Table("a"), Table("b"), Table("c"), Table("d", ["a", "b", "c"])));

        foreach (var first in model.Boxes)
        {
            foreach (var second in model.Boxes.Where(b => b != first))
            {
                var overlap = first.X < second.X + second.Width && second.X < first.X + first.Width && first.Y < second.Y + second.Height && second.Y < first.Y + first.Height;
                Assert.False(overlap, $"{first.Id} overlaps {second.Id}");
            }
        }
    }

    [Fact]
    public void ACycleAndASelfReference_AreLaidOutWithoutLooping()
    {
        var model = _service.Layout(Snapshot(Table("a", ["b"]), Table("b", ["a"]), Table("tree", ["tree"])));

        Assert.Equal(3, model.Boxes.Count);
        Assert.Equal(3, model.Edges.Count);
        Assert.All(model.Edges, e => Assert.NotEmpty(e.Lines));
    }

    [Fact]
    public void MandatoryForeignKeyHasNoCircle_AndOptionalOneHas()
    {
        var mandatory = _service.Layout(Snapshot(Table("p"), Table("c", ["p"]))).Edges.Single();
        var optional = _service.Layout(Snapshot(Table("p"), Table("c", ["p"], nullable: true))).Edges.Single();

        Assert.Null(mandatory.Circle);
        Assert.NotNull(optional.Circle);
        Assert.Equal(("c", "p"), (mandatory.ChildId, mandatory.ParentId));
    }

    [Fact]
    public void ReferencesToTablesThatAreNotInTheSnapshot_AreIgnored()
    {
        var model = _service.Layout(Snapshot(Table("c", ["gone"])));

        Assert.Empty(model.Edges);
        Assert.Single(model.Boxes);
    }

    [Fact]
    public void ASchemaQualifiesTheKey()
    {
        var model = _service.Layout(Snapshot(Table("p", schema: "s"), Table("c", ["p"], schema: "s")));

        Assert.Equal(["s.c", "s.p"], model.Boxes.Select(b => b.Id).Order());
        Assert.Single(model.Edges);
    }

    [Fact]
    public void TheEmptyModel_HasASize()
    {
        var model = _service.Layout(Snapshot());

        Assert.Empty(model.Boxes);
        Assert.True(model.Width > 0 && model.Height > 0);
    }

    [Fact]
    public void TwoHundredTablesAndFourHundredForeignKeys_AreLaidOutAtOnce()
    {
        var tables = new List<SchemaTable>();
        for (var i = 0; i < 200; i++)
        {
            var parents = new List<string>();
            if (i >= 2)
            {
                parents.Add("t" + ((i * 7) % i));
                parents.Add("t" + ((i * 13 + 1) % i));
            }

            tables.Add(Table("t" + i, [.. parents.Distinct()]));
        }

        var stopwatch = Stopwatch.StartNew();
        var model = _service.Layout(Snapshot([.. tables]));
        stopwatch.Stop();

        Assert.Equal(200, model.Boxes.Count);
        Assert.True(model.Edges.Count >= 300);
        // Generous: it catches work that explodes with the size, not machine noise.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"took {stopwatch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void TheLayoutIsDeterministic()
    {
        var snapshot = Snapshot(Table("order_item", ["order", "product"]), Table("order", ["customer"]), Table("customer"), Table("product"));

        Assert.Equal(_service.ToSvg(_service.Layout(snapshot)), _service.ToSvg(_service.Layout(snapshot)));
    }

    [Fact]
    public void TheSvg_IsWellFormed_EscapesNames_AndHasOneGroupPerBox()
    {
        var model = _service.Layout(Snapshot(Table("a<&>\"b"), Table("c", ["a<&>\"b"])));

        var svg = _service.ToSvg(model);

        var document = XDocument.Parse(svg);
        Assert.Equal("svg", document.Root!.Name.LocalName);
        Assert.Contains("a&lt;&amp;&gt;", svg, StringComparison.Ordinal);
        Assert.Equal(2, document.Descendants().Count(e => e.Name.LocalName == "g" && e.Elements().Any(c => c.Name.LocalName == "text")));
    }

    [Fact]
    public void TheCulture_DoesNotChangeTheOutput()
    {
        var snapshot = Snapshot(Table("p"), Table("c", ["p"]));
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pt-BR");
            var svg = _service.ToSvg(_service.Layout(snapshot));
            Assert.DoesNotContain("0,", svg.Split("stroke-width", 2)[0], StringComparison.Ordinal);
            Assert.Matches(@"width=""\d+(\.\d+)?""", svg);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void ThePdf_HasTheStructureOfAOnePageDocument_WithASaneXref()
    {
        var model = _service.Layout(Snapshot(Table("café", ["p"], nullable: true), Table("p")));

        var pdf = _service.ToPdf(model);

        var text = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
        Assert.Contains("/Count 1", text, StringComparison.Ordinal);
        Assert.Contains("(café) Tj", text, StringComparison.Ordinal);
        var startxref = long.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("xref", text.Substring((int)startxref, 4));
        var offsets = text[(int)startxref..].Split('\n').Where(l => l.EndsWith(" 00000 n ", StringComparison.Ordinal)).Select(l => int.Parse(l[..10], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(6, offsets.Length);
        for (var i = 0; i < offsets.Length; i++)
        {
            Assert.StartsWith($"{i + 1} 0 obj", text[offsets[i]..], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThePdf_EscapesParenthesesAndScalesALargeDrawing()
    {
        var wide = new ErDiagramModel([new ErBox("a(b)", "a(b)\\", [new ErRow("x", false, false)], 0, 0, 100, 50)], [], 40_000, 100);

        var text = Encoding.Latin1.GetString(_service.ToPdf(wide));

        Assert.Contains(@"(a\(b\)\\) Tj", text, StringComparison.Ordinal);
        Assert.Contains("/MediaBox [0 0 14400", text, StringComparison.Ordinal);
    }
}
