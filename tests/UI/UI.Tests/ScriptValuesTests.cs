using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The window of parameters and variables (ADR-MDA-067).</summary>
public sealed class ScriptValuesTests
{
    private static readonly ScriptField[] Fields = [new("id", ScriptFieldKind.Parameter), new("t", ScriptFieldKind.Variable)];

    private static ScriptValuesViewModel Window(Dictionary<string, ScriptValue> memory) =>
        new(Fields, memory, variables => "select * from " + variables["t"]);

    [Fact]
    public void AWrongValueDoesNotRun_AndARightOneIsRemembered()
    {
        var memory = new Dictionary<string, ScriptValue>();
        var values = Window(memory);
        bool? ran = null;
        values.Closed += (_, run) => ran = run;
        var (id, table) = (values.Fields[0], values.Fields[1]);
        id.Type = id.Types.Single(t => t.Value == ScriptValueType.Number);
        id.Text = "abc";
        table.Text = "clientes";

        values.RunCommand.Execute(null);

        Assert.Null(ran);
        Assert.NotNull(values.Problem);
        Assert.Equal("select * from clientes", values.Preview);

        id.Text = "7";
        values.RunCommand.Execute(null);

        Assert.True(ran);
        Assert.Equal(7L, values.Parameters()["id"]);
        Assert.Equal("clientes", values.Variables()["t"]);
        var again = Window(memory);
        Assert.Equal(("7", ScriptValueType.Number, "clientes"), (again.Fields[0].Text, again.Fields[0].Type.Value, again.Fields[1].Text));
    }

    [Theory]
    [InlineData(ScriptValueType.Number, "1,5", "1.5")]
    [InlineData(ScriptValueType.Date, "2026-12-24", "12/24/2026 00:00:00")]
    [InlineData(ScriptValueType.Boolean, "sim", "True")]
    [InlineData(ScriptValueType.Null, "ignored", "")]
    public void ValuesTakeTheirType(ScriptValueType type, string text, string expected)
    {
        var field = Window([]).Fields[0];
        field.Type = field.Types.Single(t => t.Value == type);
        field.Text = text;

        Assert.True(field.TryValue(out var value));
        Assert.Equal(expected, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
    }
}
