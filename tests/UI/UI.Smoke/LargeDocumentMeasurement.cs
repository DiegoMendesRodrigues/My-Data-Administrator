using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using MyDataAdministrator.Presentation.Controls.Editor;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>
/// Manual benchmark of the SQL editor with large documents and the TextMate highlighting on (Fase-3-aceite-editor.md §1).
/// Not part of the normal run: <c>MyDataAdministrator.UI.Smoke.exe --explicit only</c>, with MDA_MEASURE_OUT set to a file.
/// </summary>
public sealed class LargeDocumentMeasurement
{
    private const string Line = "SELECT id, name, total FROM orders WHERE total > 100 AND status = 'open'; -- comment\n";

    [Fact(Explicit = true)]
    public Task Measure() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var output = Environment.GetEnvironmentVariable("MDA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "mda-measure.txt");
            File.WriteAllText(output, string.Empty);
            void Log(string text) => File.AppendAllText(output, text + Environment.NewLine);

            Log("case;size_chars;highlight;set_and_render_ms;highlight_quiet_s;highlight_cpu_s;type_avg_ms;type_max_ms;scroll_avg_ms;heap_mb");
            foreach (var highlight in new[] { false, true })
            {
                foreach (var megabytes in new[] { 1, 5, 10, 20 })
                {
                    Run(Log, $"multiline {megabytes} MB", Build(megabytes * 1_000_000, singleLine: false), highlight);
                }

                foreach (var megabytes in new[] { 1, 5 })
                {
                    Run(Log, $"single-line {megabytes} MB", Build(megabytes * 1_000_000, singleLine: true), highlight);
                }
            }

            foreach (var highlight in new[] { false, true })
            {
                Tabs(Log, 10, 1_000_000, highlight);
                Tabs(Log, 10, 5_000_000, highlight);
            }
        },
        TestContext.Current.CancellationToken);

    [Fact(Explicit = true)]
    public Task MeasureLongLines() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var output = Environment.GetEnvironmentVariable("MDA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "mda-measure-lines.txt");
            File.WriteAllText(output, string.Empty);
            void Log(string text) => File.AppendAllText(output, text + Environment.NewLine);

            Log("mode;line_chars;open_ms;type_avg_ms;type_max_ms;heap_mb");
            foreach (var mode in new[] { "editor", "editor-wrap", "textbox" })
            {
                foreach (var chars in new[] { 10_000, 50_000, 100_000, 250_000, 500_000, 1_000_000 })
                {
                    LongLine(Log, mode, chars);
                }
            }
        },
        TestContext.Current.CancellationToken);

    private static void LongLine(Action<string> log, string mode, int chars)
    {
        var before = HeapMb();
        var text = Build(chars, singleLine: true);
        var document = new AvaloniaEditDocument();
        var host = new SqlEditorHost
        {
            Document = document,
            HighlightLimit = 1,
            FaultInjector = mode == "textbox" ? m => m == SqlEditorMode.Plain : null,
        };
        var window = new Window { Content = host, Width = 1000, Height = 700 };
        window.Show();
        Pump();
        if (mode == "editor-wrap")
        {
            host.GetVisualDescendants().OfType<TextEditor>().First().WordWrap = true;
        }

        var sw = Stopwatch.StartNew();
        document.SetText(text);
        Pump();
        var openMs = sw.Elapsed.TotalMilliseconds;
        var times = new List<double>();
        for (var i = 0; i < 10; i++)
        {
            sw.Restart();
            document.Replace((text.Length / 2) + i, 0, "x");
            Pump();
            times.Add(sw.Elapsed.TotalMilliseconds);
        }

        var heap = HeapMb() - before;
        log(string.Create(CultureInfo.InvariantCulture, $"{mode};{chars};{openMs:F0};{times.Average():F1};{times.Max():F1};{heap:F0}"));
        window.Close();
    }

    private static string Build(int chars, bool singleLine)
    {
        var builder = new StringBuilder(chars + 100);
        while (builder.Length < chars)
        {
            builder.Append(singleLine ? Line.TrimEnd('\n') + " " : Line);
        }

        return builder.ToString();
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // Longest wait for the highlighter to go quiet; set MDA_MEASURE_CAP_S to change it (default 30 minutes).
    private static double CapSeconds { get; } = double.TryParse(Environment.GetEnvironmentVariable("MDA_MEASURE_CAP_S"), CultureInfo.InvariantCulture, out var cap) ? cap : 1800;

    private static double Cpu() => Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds;

    private static double HeapMb()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(true) / 1048576.0;
    }

    private static (double QuietSeconds, double CpuSeconds) WaitForQuiet()
    {
        var wall = Stopwatch.StartNew();
        var cpuStart = Cpu();
        var calm = 0;
        var lastCpu = cpuStart;
        while (wall.Elapsed.TotalSeconds < CapSeconds && calm < 3)
        {
            var slice = Stopwatch.StartNew();
            while (slice.ElapsedMilliseconds < 500)
            {
                Pump();
                Thread.Sleep(20);
            }

            var now = Cpu();
            calm = now - lastCpu < 0.05 ? calm + 1 : 0;
            lastCpu = now;
        }

        return (wall.Elapsed.TotalSeconds - 1.5, lastCpu - cpuStart);
    }

    private static void Run(Action<string> log, string name, string text, bool highlight)
    {
        var before = HeapMb();
        var document = new AvaloniaEditDocument();
        var host = new SqlEditorHost { Document = document, HighlightLimit = highlight ? int.MaxValue : 1 };
        var window = new Window { Content = host, Width = 1000, Height = 700 };
        window.Show();
        Pump();

        var sw = Stopwatch.StartNew();
        document.SetText(text);
        Pump();
        var setMs = sw.Elapsed.TotalMilliseconds;
        var (quiet, cpu) = highlight ? WaitForQuiet() : (0, 0);

        var middle = text.Length / 2;
        var times = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            sw.Restart();
            document.Replace(middle + i, 0, "x");
            Pump();
            times.Add(sw.Elapsed.TotalMilliseconds);
        }

        var editor = host.GetVisualDescendants().OfType<TextEditor>().First();
        var lines = document.Document.LineCount;
        var scroll = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            sw.Restart();
            editor.ScrollToLine(Math.Max(1, (int)((long)lines * ((i * 7919) % 100) / 100)));
            Pump();
            scroll.Add(sw.Elapsed.TotalMilliseconds);
        }

        var heap = HeapMb() - before;
        log(string.Create(CultureInfo.InvariantCulture, $"{name};{text.Length};{highlight};{setMs:F0};{quiet:F1};{cpu:F1};{times.Average():F1};{times.Max():F1};{scroll.Average():F1};{heap:F0}"));
        window.Close();
        Pump();
        _ = HeapMb();
    }

    private static void Tabs(Action<string> log, int count, int chars, bool highlight)
    {
        var before = HeapMb();
        var windows = new List<Window>();
        var sw = Stopwatch.StartNew();
        var text = Build(chars, singleLine: false);
        for (var i = 0; i < count; i++)
        {
            var document = new AvaloniaEditDocument();
            var host = new SqlEditorHost { Document = document, HighlightLimit = highlight ? int.MaxValue : 1 };
            var window = new Window { Content = host, Width = 800, Height = 500 };
            window.Show();
            document.SetText(text);
            Pump();
            windows.Add(window);
        }

        var openMs = sw.Elapsed.TotalMilliseconds;
        var (quiet, cpu) = highlight ? WaitForQuiet() : (0, 0);
        var heap = HeapMb() - before;
        log(string.Create(CultureInfo.InvariantCulture, $"{count} tabs x {chars / 1_000_000} MB;{chars * count};{highlight};{openMs:F0};{quiet:F1};{cpu:F1};;;;{heap:F0}"));
        foreach (var window in windows)
        {
            window.Close();
        }

        Pump();
        _ = HeapMb();
    }
}
