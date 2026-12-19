namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>Limits of the session manager.</summary>
/// <param name="MaxSessionsPerConnection">Open sessions allowed per connection profile (RF-MDA-006).</param>
/// <param name="CloseTimeout">How long closing waits for cancelled operations before disposing the session.</param>
public sealed record ConnectivityOptions(int MaxSessionsPerConnection = 8, TimeSpan? CloseTimeout = null)
{
    /// <summary>Effective close timeout (10 seconds by default).</summary>
    public TimeSpan EffectiveCloseTimeout => CloseTimeout ?? TimeSpan.FromSeconds(10);
}
