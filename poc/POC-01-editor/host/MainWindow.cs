using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;

namespace Poc01;

/// <summary>Janela de controle da POC-01: alterna o editor candidato e registra medições.</summary>
public sealed class MainWindow : Window
{
    private readonly ContentControl _host = new();
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, Height = 170 };
    private readonly ComboBox _kind = new() { ItemsSource = new[] { "AvaloniaEdit", "CodeMirror6-WebView" }, SelectedIndex = 0 };
    private readonly ComboBox _size = new() { ItemsSource = new[] { 1, 10, 20 }, SelectedIndex = 1 };
    private TextEditor? _avalonia;
    private NativeWebView? _web;
    private TaskCompletionSource<bool> _webReady = new();
    private TaskCompletionSource<string?>? _roundTrip;

    public MainWindow(string[] args)
    {
        Title = "POC-01 editor SQL";
        Width = 1100;
        Height = 760;

        var open = Button("Abrir editor", async () => await OpenEditorAsync());
        var load = Button("Carregar script", async () => await LoadScriptAsync());
        var comp = Button("Completions 5000", async () => await CompletionsAsync());
        var mem = Button("Memória", () => Log($"WorkingSet={Environment.WorkingSet / 1024 / 1024} MiB"));
        var kill = Button("Fechar editor", () => { _host.Content = null; _avalonia = null; _web = null; GC.Collect(); Log("editor removido"); });
        var menu = new Button { Content = "Menu/Flyout sobre o editor" };
        menu.Flyout = new Flyout { Content = new TextBlock { Text = "Flyout Avalonia: deve aparecer por cima do editor", Margin = new Thickness(8) } };

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6) };
        foreach (var c in new Control[] { _kind, _size, open, load, comp, mem, kill, menu }) bar.Children.Add(c);

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_log, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_log);
        root.Children.Add(_host);
        Content = root;

        Log($"OS={System.Runtime.InteropServices.RuntimeInformation.OSDescription} sessão={Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "n/a"}");
        if (args.Contains("--bench")) Opened += async (_, _) => await BenchAsync();
    }

    private static Button Button(string text, Action a)
    {
        var b = new Button { Content = text };
        b.Click += (_, _) => a();
        return b;
    }

    private static Button Button(string text, Func<Task> a)
    {
        var b = new Button { Content = text };
        b.Click += async (_, _) => await a();
        return b;
    }

    private void Log(string s)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {s}";
        Dispatcher.UIThread.Post(() => { _log.Text += line + "\n"; _log.CaretIndex = _log.Text.Length; });
        Console.WriteLine(line);
    }

    private async Task OpenEditorAsync()
    {
        var sw = Stopwatch.StartNew();
        if ((string?)_kind.SelectedItem == "AvaloniaEdit")
        {
            _avalonia = new TextEditor { ShowLineNumbers = true, FontFamily = "Consolas,Menlo,monospace", FontSize = 14 };
            var reg = new RegistryOptions(ThemeName.LightPlus);
            var tm = _avalonia.InstallTextMate(reg);
            tm.SetGrammar(reg.GetScopeByLanguageId(reg.GetLanguageByExtension(".sql").Id));
            _host.Content = _avalonia;
            _web = null;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Loaded);
            Log($"AvaloniaEdit pronto em {sw.ElapsedMilliseconds} ms");
        }
        else
        {
            _webReady = new();
            _web = new NativeWebView();
            _web.WebMessageReceived += (_, e) => OnWebMessage(e.Body);
            _web.ProcessTerminated += (_, _) => Log("ProcessTerminated: recriar o editor e restaurar o texto espelhado no .NET");
            var firstNavigation = true;
            _web.NavigationStarted += (_, e) =>
            {
                if (firstNavigation) { firstNavigation = false; return; }
                e.Cancel = true;
                var target = e.Request?.ToString() ?? "";
                Log("navegação externa bloqueada: " + target[..Math.Min(60, target.Length)]);
            };
            _host.Content = _web;
            _avalonia = null;
            var html = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "editor.html"));
            _web.NavigateToString(html);
            await Task.WhenAny(_webReady.Task, Task.Delay(15000));
            Log(_webReady.Task.IsCompleted ? $"CodeMirror pronto em {sw.ElapsedMilliseconds} ms (adaptador: {_web.AdapterInfo})" : "TIMEOUT: editor não ficou pronto em 15 s");
        }
    }

    private void OnWebMessage(string? body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body ?? "{}");
            var type = doc.RootElement.GetProperty("type").GetString();
            switch (type)
            {
                case "ready": _webReady.TrySetResult(true); break;
                case "executeRequested": Log("executeRequested recebido (Ctrl+Enter/F5 com foco no editor)"); break;
                case "textChanged": break;
                default: Log("mensagem desconhecida rejeitada: " + type); break;
            }
        }
        catch (Exception ex) { Log("mensagem inválida rejeitada: " + ex.Message); }
    }

    private async Task LoadScriptAsync()
    {
        var text = SqlSample.Generate((int)_size.SelectedItem!);
        var sw = Stopwatch.StartNew();
        if (_avalonia is not null)
        {
            _avalonia.Text = text;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
        }
        else if (_web is not null)
        {
            await _web.InvokeScript("window.mda.setText(" + JsonSerializer.Serialize(text) + ")");
            var back = await _web.InvokeScript("String(window.mda.getText().length)");
            Log("texto no editor (chars): " + back);
        }
        else { Log("abra um editor antes"); return; }
        Log($"carga de {text.Length / 1024 / 1024} MiB em {sw.ElapsedMilliseconds} ms; WorkingSet={Environment.WorkingSet / 1024 / 1024} MiB");
    }

    private async Task CompletionsAsync()
    {
        var items = SqlSample.Completions(5000);
        var sw = Stopwatch.StartNew();
        if (_web is not null)
        {
            var json = JsonSerializer.Serialize(items.Select(i => new { label = i, type = "keyword" }));
            await _web.InvokeScript("window.mda.setCompletions(" + JsonSerializer.Serialize(json) + ")");
            var pong = await _web.InvokeScript("window.mda.ping()");
            Log($"5000 completions enviadas e ping={pong} em {sw.ElapsedMilliseconds} ms (ida e volta)");
        }
        else Log("AvaloniaEdit: popup de completion é testado manualmente (CompletionWindow); sem ponte a medir");
    }

    /// <summary>Medição automática (--bench): abre, carrega 10 MiB e registra tempos e memória.</summary>
    private async Task BenchAsync()
    {
        var results = new Dictionary<string, object>();
        foreach (var kind in new[] { "AvaloniaEdit", "CodeMirror6-WebView" })
        {
            _kind.SelectedItem = kind;
            var before = Environment.WorkingSet;
            var sw = Stopwatch.StartNew();
            try
            {
                await OpenEditorAsync();
                var openMs = sw.ElapsedMilliseconds;
                sw.Restart();
                await LoadScriptAsync();
                await Task.Delay(1500);
                results[kind] = new { openMs, loadMs = sw.ElapsedMilliseconds, workingSetMiBBefore = before / 1024 / 1024, workingSetMiBAfter = Environment.WorkingSet / 1024 / 1024 };
            }
            catch (Exception ex) { results[kind] = new { error = ex.Message }; }
        }
        var json = JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "bench-result.json"), json);
        Log("bench concluído:\n" + json);
        Close();
    }
}
