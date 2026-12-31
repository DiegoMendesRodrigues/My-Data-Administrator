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

    public async Task<Result<string?>> FindNewerAsync(string currentVersion, bool automatic, CancellationToken cancellationToken)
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

        var latest = await feed.GetLatestTagAsync(cancellationToken);
        if (latest.IsFailure)
        {
            return latest.Error!;
        }

        return Result<string?>.Success(
            Parse(latest.Value) is { } published && Parse(currentVersion) is { } current && published > current
                ? published.ToString(3)
                : null);
    }

    // "v1.2.3" or "1.2.3"; anything else, such as a pre-release, is not offered.
    private static Version? Parse(string? tag) =>
        tag is not null && Version.TryParse(tag.StartsWith('v') ? tag[1..] : tag, out var version) && version.Build >= 0 && version.Revision < 0
            ? version
            : null;
}
