namespace MyDataAdministrator.UI.Tests;

/// <summary>Waits for what a view model does in the background, instead of a fixed pause that a busy machine makes too short.</summary>
internal static class Wait
{
    public static async Task ForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the view model.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
