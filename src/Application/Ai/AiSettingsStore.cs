using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Ai;

/// <summary>AI preferences in the preferences table; anything missing means off.</summary>
internal sealed class AiSettingsStore(IPreferenceRepository preferences)
{
    internal const string EnabledKey = "ai.enabled";
    internal const string MaskNamesKey = "ai.context.mask_names";
    internal const string MaxCharactersKey = "ai.context.max_chars";
    internal const int MinCharacters = 2_000;
    internal const int MaxCharacters = 200_000;

    public async Task<AiSettingsDto> LoadAsync(CancellationToken cancellationToken)
    {
        var defaults = AiSettingsDto.Default;
        var enabled = await ReadAsync(EnabledKey, cancellationToken);
        var mask = await ReadAsync(MaskNamesKey, cancellationToken);
        var max = await ReadAsync(MaxCharactersKey, cancellationToken);
        return new AiSettingsDto(
            bool.TryParse(enabled, out var on) && on,
            bool.TryParse(mask, out var masked) ? masked : defaults.MaskNames,
            int.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m is >= MinCharacters and <= MaxCharacters ? m : defaults.MaxContextCharacters);
    }

    public async Task<Result<Unit>> SaveAsync(AiSettingsDto settings, CancellationToken cancellationToken)
    {
        if (settings.MaxContextCharacters is < MinCharacters or > MaxCharacters)
        {
            return Error.Validation("ai.context_limit_invalid", $"The limit of the context must be between {MinCharacters} and {MaxCharacters} characters.");
        }

        var saved = await preferences.SetAsync(EnabledKey, settings.Enabled.ToString(), cancellationToken);
        if (saved.IsFailure)
        {
            return saved;
        }

        saved = await preferences.SetAsync(MaskNamesKey, settings.MaskNames.ToString(), cancellationToken);
        return saved.IsFailure
            ? saved
            : await preferences.SetAsync(MaxCharactersKey, settings.MaxContextCharacters.ToString(CultureInfo.InvariantCulture), cancellationToken);
    }

    private async Task<string?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(key, cancellationToken);
        return read.IsSuccess ? read.Value : null;
    }
}
