using MyDataAdministrator.Application.Abstractions.Persistence;

namespace MyDataAdministrator.Application.Common;

/// <summary>Reads preferences that have a default.</summary>
internal static class PreferenceReading
{
    /// <summary>The value, or <c>null</c> when it was never set or could not be read: the caller uses its default.</summary>
    public static async Task<string?> GetOrNullAsync(this IPreferenceRepository preferences, string key, CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(key, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess ? read.Value : null;
    }
}
