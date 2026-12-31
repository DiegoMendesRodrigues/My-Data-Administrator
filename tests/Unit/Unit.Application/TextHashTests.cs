using System.Text;
using MyDataAdministrator.Application.Common;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The canonical text whose hash ties a confirmation to what was shown.</summary>
public sealed class TextHashTests
{
    [Fact]
    public void AppendField_KeepsApartFieldsThatWouldJoinTheSame()
    {
        Assert.Equal("1:a|2:bc|", Fields("a", "bc"));
        Assert.Equal("2:ab|1:c|", Fields("ab", "c"));
        Assert.Equal("~|0:|", Fields(null, string.Empty));
    }

    private static string Fields(params string?[] values)
    {
        var text = new StringBuilder();
        foreach (var value in values)
        {
            text.AppendField(value);
        }

        return text.ToString();
    }
}
