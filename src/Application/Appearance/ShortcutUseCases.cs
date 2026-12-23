using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Appearance;

/// <summary>Shortcut changes as one JSON value of the <c>preferences</c> table.</summary>
internal sealed class ShortcutUseCases(IPreferenceRepository preferences) : IShortcutUseCases
{
    internal const string Key = "shortcuts.overrides";
    private const int MaxLength = 64;

    public async Task<Result<IReadOnlyDictionary<string, string>>> GetAsync(CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(Key, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error;
        }

        try
        {
            var stored = read.Value is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(read.Value);
            return (stored ?? []).Where(p => IsValid(p.Key, p.Value)).ToDictionary();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    public Task<Result<Unit>> SaveAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return changes.All(p => IsValid(p.Key, p.Value))
            ? preferences.SetAsync(Key, JsonSerializer.Serialize(changes), cancellationToken)
            : Task.FromResult<Result<Unit>>(Error.Validation("shortcuts.invalid", "A shortcut is not valid."));
    }

    private static bool IsValid(string id, string? gesture) =>
        id.Length is > 0 and <= MaxLength && id.All(char.IsAsciiLetterOrDigit)
        && gesture is { Length: <= MaxLength } && gesture.All(c => char.IsAsciiLetterOrDigit(c) || c == '+');
}
