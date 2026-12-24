using MyDataAdministrator.Presentation.Controls.Services;

namespace MyDataAdministrator.UI.Smoke;

public sealed class AnswerViewTests
{
    [Fact]
    public void Reads_headings_lists_and_leaves_fenced_blocks_out()
    {
        var lines = AnswerView.Parse("## Tabela\n* **id** column:\n    + Chave primária.\n\n```sql\nSELECT 1;\n```\n1. Fim");

        Assert.Equal(
            [
                new AnswerView.Line(AnswerView.LineKind.Heading, 0, "", "Tabela"),
                new AnswerView.Line(AnswerView.LineKind.Item, 0, "•", "**id** column:"),
                new AnswerView.Line(AnswerView.LineKind.Item, 1, "•", "Chave primária."),
                new AnswerView.Line(AnswerView.LineKind.Item, 0, "1.", "Fim"),
            ],
            lines);
    }
}
