using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Manual;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The user manual, in its own window (ADR-MDA-106). Ctrl+F searches, F3 and Shift+F3 walk the results, Esc closes.</summary>
public partial class UserManualWindow : Window
{
    // The screenshots are taken at twice the size they are shown, to stay sharp on scaled screens.
    private const double ShotScale = 2;

    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush Match = new SolidColorBrush(Color.Parse("#66FFD54A"));
    private static readonly IBrush CurrentMatch = new SolidColorBrush(Color.Parse("#CCFF9800"));

    private readonly Dictionary<int, Control> _segments = [];
    private readonly Dictionary<string, Control> _sections = new(StringComparer.Ordinal);
    private readonly List<Bitmap> _bitmaps = [];
    private ManualChapter? _drawn;

    /// <summary>Creates the window; the content comes from the data context.</summary>
    public UserManualWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    /// <summary>Folder of the screenshots of the manual's language; a missing image shows its caption instead.</summary>
    public string? ImageFolder { get; init; }

    private UserManualViewModel? Manual => DataContext as UserManualViewModel;

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        ReleaseImages();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (Manual is not { } manual)
        {
            return;
        }

        manual.HighlightsChanged += (_, _) => Draw(manual, force: true);
        manual.ScrollRequested += (_, target) => Dispatcher.UIThread.Post(() => BringIntoView(target.Section, target.Segment), DispatcherPriority.Background);
        manual.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(UserManualViewModel.Chapter))
            {
                Draw(manual, force: false);
            }
        };
        Draw(manual, force: true);
    }

    private void BringIntoView(string? section, int? segment)
    {
        var target = segment is { } index && _segments.TryGetValue(index, out var text) ? text
            : section is not null && _sections.TryGetValue(section, out var heading) ? heading : null;
        if (target?.TranslatePoint(default, Body) is { } point)
        {
            // A little above the target, so that it is not glued to the top.
            Scroll.Offset = new Vector(0, Math.Max(0, point.Y + Body.Margin.Top - 16));
        }
    }

    private void Draw(UserManualViewModel manual, bool force)
    {
        if (!force && ReferenceEquals(_drawn, manual.Chapter))
        {
            return;
        }

        var changed = !ReferenceEquals(_drawn, manual.Chapter);
        _drawn = manual.Chapter;
        _segments.Clear();
        _sections.Clear();
        ReleaseImages();
        Body.Children.Clear();
        if (changed)
        {
            Scroll.Offset = default;
        }

        var hits = manual.Hits.ToLookup(h => h.Segment);
        foreach (var section in manual.Chapter.Sections)
        {
            foreach (var block in section.Blocks)
            {
                var control = Build(manual, section, block, hits);
                Body.Children.Add(control);
                _sections.TryAdd(section.Id, control);
            }
        }
    }

    private Control Build(UserManualViewModel manual, ManualSection section, ManualBlock block, ILookup<int, ManualHit> hits)
    {
        SelectableTextBlock Text(ManualSegment segment) => Styled(manual, segment, hits[segment.Index]);

        switch (block.Kind)
        {
            case ManualBlockKind.Heading:
                var title = Text(block.Segments[0]);
                title.Foreground = Accent;
                title.FontWeight = FontWeight.SemiBold;
                title.FontSize = section.Level switch { 1 => 28, 2 => 21, _ => 17 };
                title.Margin = new Thickness(0, section.Level == 1 ? 0 : 14, 0, 2);
                return title;
            case ManualBlockKind.Bullets:
            case ManualBlockKind.Numbers:
                var list = new StackPanel { Spacing = 6, Margin = new Thickness(12, 0, 0, 0) };
                for (var i = 0; i < block.Segments.Count; i++)
                {
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("24,*") };
                    row.Children.Add(new TextBlock { Text = block.Kind == ManualBlockKind.Bullets ? "•" : $"{i + 1}." });
                    var item = Text(block.Segments[i]);
                    Grid.SetColumn(item, 1);
                    row.Children.Add(item);
                    list.Children.Add(row);
                }

                return list;
            case ManualBlockKind.Code:
                var code = Text(block.Segments[0]);
                code.FontFamily = new FontFamily("Consolas,Menlo,DejaVu Sans Mono,monospace");
                return Framed(code, Brushes.Gray);
            case ManualBlockKind.Note:
                return Framed(Text(block.Segments[0]), Accent);
            case ManualBlockKind.Image:
                var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 6) };
                var caption = Text(block.Segments[0]);
                if (Load(block.Shot!) is { } bitmap)
                {
                    var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = bitmap.PixelSize.Width / ShotScale };
                    RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
                    Avalonia.Automation.AutomationProperties.SetName(image, block.Segments[0].Text);
                    panel.Children.Add(new Border
                    {
                        BorderBrush = Brushes.Gray,
                        BorderThickness = new Thickness(1),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Child = image,
                    });
                }
                else
                {
                    panel.Children.Add(Framed(new TextBlock { Text = Strings.ManualShotMissing, Opacity = 0.7 }, Brushes.Gray));
                }

                caption.FontSize = 12;
                caption.Opacity = 0.75;
                caption.TextAlignment = TextAlignment.Center;
                panel.Children.Add(caption);
                return panel;
            default:
                return Text(block.Segments[0]);
        }
    }

    private static Border Framed(Control content, IBrush brush) => new()
    {
        BorderBrush = brush,
        BorderThickness = new Thickness(3, 0, 0, 0),
        Background = new SolidColorBrush(Color.Parse("#14808080")),
        Padding = new Thickness(12, 8),
        Child = content,
    };

    private SelectableTextBlock Styled(UserManualViewModel manual, ManualSegment segment, IEnumerable<ManualHit> hits)
    {
        var block = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, LineSpacing = 4 };
        var found = hits.ToList();
        var start = 0;
        foreach (var run in segment.Runs)
        {
            if (run.Link is { } target)
            {
                var link = new HyperlinkButton { Content = run.Text, Padding = default };
                link.Click += (_, _) => manual.Open(target);
                if (found.Any(h => h.Start < start + run.Text.Length && h.Start + h.Length > start))
                {
                    link.Background = Match;
                }

                block.Inlines!.Add(new InlineUIContainer(link) { BaselineAlignment = BaselineAlignment.TextBottom });
            }
            else
            {
                // The run is cut where a result of the search starts and ends, to paint it.
                var cuts = found.SelectMany(h => new[] { h.Start - start, h.Start + h.Length - start })
                    .Where(c => c > 0 && c < run.Text.Length).Append(0).Append(run.Text.Length).Distinct().Order().ToList();
                for (var i = 0; i + 1 < cuts.Count; i++)
                {
                    var at = start + cuts[i];
                    var piece = new Run(run.Text[cuts[i]..cuts[i + 1]]);
                    if (run.Bold)
                    {
                        piece.FontWeight = FontWeight.Bold;
                    }

                    if (run.Italic)
                    {
                        piece.FontStyle = FontStyle.Italic;
                    }

                    if (run.Code)
                    {
                        piece.FontFamily = new FontFamily("Consolas,Menlo,DejaVu Sans Mono,monospace");
                    }

                    if (found.FirstOrDefault(h => at >= h.Start && at < h.Start + h.Length) is { } hit)
                    {
                        piece.Background = hit == manual.CurrentHit ? CurrentMatch : Match;
                    }

                    block.Inlines!.Add(piece);
                }
            }

            start += run.Text.Length;
        }

        _segments[segment.Index] = block;
        return block;
    }

    private Bitmap? Load(string shot)
    {
        var path = ImageFolder is null ? null : Path.Combine(ImageFolder, shot + ".png");
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        var bitmap = new Bitmap(path);
        _bitmaps.Add(bitmap);
        return bitmap;
    }

    private void ReleaseImages()
    {
        foreach (var bitmap in _bitmaps)
        {
            bitmap.Dispose();
        }

        _bitmaps.Clear();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        else if ((e.Key == Key.F3 || (e.Key == Key.Enter && SearchBox.IsFocused)) && Manual is { } manual)
        {
            (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? manual.PreviousCommand : manual.NextCommand).Execute(null);
        }
        else if (e.Key == Key.Escape)
        {
            Close();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
