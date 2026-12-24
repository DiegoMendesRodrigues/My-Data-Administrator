using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>
/// The text a model answered, with the little Markdown it usually writes drawn instead of shown: headings, lists, bold and
/// inline code. Fenced blocks are left out, because the SQL has boxes of its own. Nothing in the text is followed or loaded.
/// </summary>
public sealed partial class AnswerView : StackPanel
{
    /// <summary>The answer.</summary>
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<AnswerView, string?>(nameof(Text));

    private static readonly FontFamily Monospace = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

    /// <summary>Creates the view.</summary>
    public AnswerView() => Spacing = 4;

    /// <summary>The answer.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>One line of the answer: its kind, how deep it is in a list and its text.</summary>
    public readonly record struct Line(LineKind Kind, int Level, string Marker, string Content);

    /// <summary>Kind of a line.</summary>
    public enum LineKind
    {
        /// <summary>Running text.</summary>
        Paragraph,

        /// <summary>A title.</summary>
        Heading,

        /// <summary>An item of a list.</summary>
        Item,
    }

    /// <summary>Reads the lines to draw.</summary>
    public static IReadOnlyList<Line> Parse(string? text)
    {
        var lines = new List<Line>();
        var fenced = false;
        foreach (var raw in (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
        {
            var trimmed = raw.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced || trimmed.Length == 0)
            {
                continue;
            }

            var indent = raw.Length - raw.TrimStart().Length;
            if (HeadingLine().Match(trimmed) is { Success: true } heading)
            {
                lines.Add(new Line(LineKind.Heading, 0, string.Empty, heading.Groups[1].Value));
            }
            else if (ItemLine().Match(trimmed) is { Success: true } item)
            {
                var marker = item.Groups[1].Value;
                lines.Add(new Line(LineKind.Item, indent >= 2 ? 1 : 0, char.IsDigit(marker[0]) ? marker : "•", item.Groups[2].Value));
            }
            else
            {
                lines.Add(new Line(LineKind.Paragraph, 0, string.Empty, trimmed));
            }
        }

        return lines;
    }

    [GeneratedRegex(@"^#{1,6}\s+(.+)$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^([-*+]|\d{1,3}[.)])\s+(.+)$")]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"(\*\*[^*]+\*\*|`[^`]+`)")]
    private static partial Regex Marked();

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty)
        {
            return;
        }

        Children.Clear();
        AutomationProperties.SetName(this, Text ?? string.Empty);
        foreach (var line in Parse(Text))
        {
            Children.Add(Draw(line));
        }
    }

    private static Control Draw(Line line)
    {
        var block = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Inlines = [] };
        foreach (var piece in Marked().Split(line.Content))
        {
            if (piece.Length > 4 && piece.StartsWith("**", StringComparison.Ordinal) && piece.EndsWith("**", StringComparison.Ordinal))
            {
                block.Inlines.Add(new Run(piece[2..^2]) { FontWeight = FontWeight.SemiBold });
            }
            else if (piece.Length > 2 && piece[0] == '`' && piece[^1] == '`')
            {
                block.Inlines.Add(new Run(piece[1..^1]) { FontFamily = Monospace });
            }
            else if (piece.Length > 0)
            {
                block.Inlines.Add(new Run(piece));
            }
        }

        if (line.Kind == LineKind.Heading)
        {
            block.FontWeight = FontWeight.Bold;
            block.Margin = new Thickness(0, 6, 0, 2);
            return block;
        }

        if (line.Kind == LineKind.Paragraph)
        {
            return block;
        }

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(4 + line.Level * 16, 0, 0, 0) };
        var marker = new TextBlock { Text = line.Level > 0 && line.Marker == "•" ? "◦" : line.Marker };
        marker[!TextBlock.ForegroundProperty] = marker.GetResourceObservable("IconBlueBrush").ToBinding();
        Grid.SetColumn(block, 1);
        row.Children.Add(marker);
        row.Children.Add(block);
        return row;
    }
}
