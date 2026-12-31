using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Updates;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Updates;

internal sealed class UpdateCheckUseCases(IPreferenceRepository preferences, IReleaseFeed feed, TimeProvider time) : IUpdateCheckUseCases
{
    internal const string EnabledKey = "updates.check_enabled";
    internal const string LastCheckKey = "updates.last_check";

    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    public async Task<Result<bool>> GetEnabledAsync(CancellationToken cancellationToken)
    {
        var stored = await preferences.GetAsync(EnabledKey, cancellationToken);
        return stored.IsSuccess ? stored.Value == "true" : stored.Error!;
    }

    public Task<Result<Unit>> SetEnabledAsync(bool enabled, CancellationToken cancellationToken) =>
        preferences.SetAsync(EnabledKey, enabled ? "true" : "false", cancellationToken);

    public async Task<Result<string?>> FindOtherAsync(string currentVersion, bool automatic, CancellationToken cancellationToken)
    {
        if (automatic)
        {
            var enabled = await GetEnabledAsync(cancellationToken);
            if (enabled.IsFailure || !enabled.Value)
            {
                return Result<string?>.Success(null);
            }

            var last = await preferences.GetAsync(LastCheckKey, cancellationToken);
            if (last.IsSuccess
                && DateTimeOffset.TryParse(last.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                && time.GetUtcNow() - at < Interval)
            {
                return Result<string?>.Success(null);
            }

            await preferences.SetAsync(LastCheckKey, time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture), cancellationToken);
        }

        var latest = await feed.GetLatestVersionAsync(cancellationToken);
        if (latest.IsFailure)
        {
            return latest.Error!;
        }

        // Any other version is a new one: the site says which version is current.
        return Result<string?>.Success(latest.Value == currentVersion ? null : latest.Value);
    }
}
