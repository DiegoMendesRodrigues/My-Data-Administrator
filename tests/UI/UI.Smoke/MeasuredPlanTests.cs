using Avalonia.Controls;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>"Run and measure" on a plan view: it asks, runs only after the confirmation and shows the result (ADR-MDA-068).</summary>
public sealed class MeasuredPlanTests
{
    [Fact]
    public Task MeasureAsksFirst_AndShowsTheMeasuredPlan() => HeadlessSession.Current.Dispatch(
        async Task<bool> () => await ExerciseAsync(),
        TestContext.Current.CancellationToken);

    private static async Task<bool> ExerciseAsync()
    {
        var runs = new List<string?>();
        PlanTreeDto? shown = null;
        var node = new PlanNode("Seq Scan", "clientes", null, 2, 1.5, [], []);
        var measured = new PlanTreeDto(node with { ActualRows = 5_000, ActualMilliseconds = 12.5, Loops = 1 }, "raw", "EXPLAIN ANALYZE") { Measured = true };
        var model = new PlanViewModel(
            new PlanTreeDto(node, "raw", "EXPLAIN") { CanMeasure = true },
            measurement: new PlanMeasurement(
                "SELECT * FROM clientes",
                (token, _) =>
                {
                    runs.Add(token);
                    return Task.FromResult(Result<MeasuredPlanDto>.Success(token is null
                        ? new MeasuredPlanDto(new ConfirmationRequestDto("t1", null, "Read", false, true, DateTimeOffset.MaxValue), null)
                        : new MeasuredPlanDto(null, measured)));
                },
                plan => shown = plan));
        var window = new Window { Width = 900, Height = 420, Content = new PlanView { DataContext = model } };
        window.Show();

        await model.MeasureCommand.ExecuteAsync(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(model.IsAsking);
        Assert.Null(shown);
        if (Environment.GetEnvironmentVariable("MDA_SMOKE_SCREENSHOTS") is { Length: > 0 } folder)
        {
            using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)!;
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, "05-plan-measure.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        await model.MeasureCommand.ExecuteAsync(null);

        Assert.Equal([null, "t1"], runs);
        Assert.False(model.IsAsking);
        var after = new PlanViewModel(shown!);
        Assert.False(after.CanMeasure);
        Assert.Contains("5.000", after.Roots[0].Summary.Replace(',', '.'), StringComparison.Ordinal);
        window.Close();
        return true;
    }
}
