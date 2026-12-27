using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The running operation of a page (component C1): it shows after half a second and can be cancelled from its first moment.</summary>
public sealed class OperationViewModelTests
{
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Action> _timers = [];

        public TimeSpan? Asked { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Asked = dueTime;
            _timers.Add(() => callback(state));
            return new Nothing();
        }

        public void Elapse() => _timers.ForEach(t => t());

        private sealed class Nothing : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePanel_ShowsOnlyAfterTheDelay_AndNeverForAnOperationThatEnded()
    {
        var time = new ManualTime();
        var operation = new OperationViewModel(time);

        var run = operation.Begin("working");

        Assert.True(operation.IsRunning);
        Assert.False(operation.IsShown);
        Assert.Equal(OperationViewModel.Delay, time.Asked);
        time.Elapse();
        for (var i = 0; i < 100 && !operation.IsShown; i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(operation.IsShown);
        run.Dispose();
        Assert.False(operation.IsShown);

        var quick = operation.Begin("again");
        quick.Dispose();
        time.Elapse();
        await Task.Delay(50, Ct);
        Assert.False(operation.IsShown);
    }

    [Fact]
    public void AnOperationThatEnded_MayStillBeAskedToStop()
    {
        var operation = new OperationViewModel(new ManualTime());
        var run = operation.Begin("working");
        run.Dispose();

        // What a window that closes after writing does (it closed the application).
        run.Cancel();
        run.Dispose();

        Assert.False(operation.IsRunning);
    }

    [Fact]
    public void Cancel_IsAvailableFromTheStart_AndCancelsTheToken()
    {
        var operation = new OperationViewModel(new ManualTime());
        Assert.False(operation.CancelCommand.CanExecute(null));

        using var run = operation.Begin("working");
        var token = run.Token;
        Assert.True(operation.CancelCommand.CanExecute(null));
        operation.CancelCommand.Execute(null);

        Assert.True(token.IsCancellationRequested);
        Assert.False(operation.CancelCommand.CanExecute(null));
    }
}
