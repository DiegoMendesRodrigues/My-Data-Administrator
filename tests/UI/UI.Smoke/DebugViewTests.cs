using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Smoke;

public sealed class DebugViewTests
{
    private sealed class NoRunner : IUseCaseRunner
    {
        public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
            where TUseCase : notnull => throw new NotSupportedException();
    }

    [Fact]
    public Task TheDebuggerShowsTheSourceTheArgumentsAndTheVariables() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var model = new DebugViewModel(new NoRunner()) { RoutineName = "public.soma" };
            model.Arguments.Add(new DebugArgumentViewModel(new DebugParameter("a", "integer", true), 1));
            model.Lines.Add(new DebugLineViewModel(1, "BEGIN", false));
            model.Lines.Add(new DebugLineViewModel(2, "  total := a + 1;", true) { IsBreakpoint = true, IsCurrent = true });
            model.Variables.Add(new DebugVariableRow("total", "NULL"));
            var window = new Window { Width = 1000, Height = 700, Content = new DebugView { DataContext = model } };
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("  total := a + 1;", texts);
            Assert.Contains("a (integer)", texts);
            Assert.Contains("total", texts);
            if (Environment.GetEnvironmentVariable("MDA_SMOKE_SCREENSHOTS") is { Length: > 0 } folder)
            {
                using var frame = HeadlessWindowExtensions.CaptureRenderedFrame(window)!;
                Directory.CreateDirectory(folder);
                frame.Save(Path.Combine(folder, "06-debugger.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            window.Close();
        },
        CancellationToken.None);
}
