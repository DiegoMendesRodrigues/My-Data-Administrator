using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Audit;

namespace MyDataAdministrator.Application.Audit;

/// <summary>Reads the audit switch and retention from the preferences table (ADR-MDA-016).</summary>
internal sealed class AuditSettingsStore(IPreferenceRepository preferences)
{
    internal const string EnabledKey = "audit.enabled";
    internal const string RetentionDaysKey = "audit.retention_days";
    internal const string MaxEntriesKey = "audit.max_entries";

    /// <summary>Loads the settings; anything missing or invalid falls back to the ADR-MDA-016 defaults.</summary>
    public async Task<AuditSettings> LoadAsync(CancellationToken cancellationToken)
    {
        var defaults = AuditSettings.Default;
        var enabled = await ReadAsync(EnabledKey, cancellationToken);
        var days = await ReadAsync(RetentionDaysKey, cancellationToken);
        var max = await ReadAsync(MaxEntriesKey, cancellationToken);

        var settings = new AuditSettings(
            bool.TryParse(enabled, out var on) ? on : defaults.Enabled,
            int.TryParse(days, NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? d : defaults.RetentionDays,
            int.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? m : defaults.MaxEntries);

        return settings.IsValid ? settings : defaults;
    }

    private async Task<string?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(key, cancellationToken);
        return read.IsSuccess ? read.Value : null;
    }
}
