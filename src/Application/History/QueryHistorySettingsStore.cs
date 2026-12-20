using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.History;

/// <summary>Reads and writes the history mode and retention in the preferences table.</summary>
internal sealed class QueryHistorySettingsStore(IPreferenceRepository preferences)
{
    internal const string ModeKey = "history.mode";
    internal const string RetentionDaysKey = "history.retention_days";
    internal const string MaxEntriesKey = "history.max_entries";

    /// <summary>Loads the settings; anything missing or invalid falls back to the ADR-MDA-006 defaults.</summary>
    public async Task<QueryHistorySettings> LoadAsync(CancellationToken cancellationToken)
    {
        var defaults = QueryHistorySettings.Default;
        var mode = await ReadAsync(ModeKey, cancellationToken);
        var days = await ReadAsync(RetentionDaysKey, cancellationToken);
        var max = await ReadAsync(MaxEntriesKey, cancellationToken);

        var settings = new QueryHistorySettings(
            Enum.TryParse<QueryHistoryMode>(mode, ignoreCase: false, out var parsedMode) && Enum.IsDefined(parsedMode)
                ? parsedMode
                : defaults.Mode,
            int.TryParse(days, NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? d : defaults.RetentionDays,
            int.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? m : defaults.MaxEntries);

        return settings.IsValid ? settings : defaults;
    }

    /// <summary>Saves the settings; the caller has already validated them.</summary>
    public async Task<Result<Unit>> SaveAsync(QueryHistorySettings settings, CancellationToken cancellationToken)
    {
        var saved = await preferences.SetAsync(ModeKey, settings.Mode.ToString(), cancellationToken);
        if (saved.IsFailure)
        {
            return saved;
        }

        saved = await preferences.SetAsync(
            RetentionDaysKey, settings.RetentionDays.ToString(CultureInfo.InvariantCulture), cancellationToken);
        if (saved.IsFailure)
        {
            return saved;
        }

        return await preferences.SetAsync(
            MaxEntriesKey, settings.MaxEntries.ToString(CultureInfo.InvariantCulture), cancellationToken);
    }

    private async Task<string?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(key, cancellationToken);
        return read.IsSuccess ? read.Value : null;
    }
}
