using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Appearance;

/// <summary>Theme and visible bars in the <c>preferences</c> table; never holds anything sensitive.</summary>
internal sealed class AppearanceUseCases(IPreferenceRepository preferences) : IAppearanceUseCases
{
    internal const string ThemeKey = "appearance.theme";
    internal const string NavigatorKey = "appearance.show_navigator";
    internal const string ToolbarKey = "appearance.show_toolbar";
    internal const string StatusBarKey = "appearance.show_status_bar";
    internal const string LanguageKey = "appearance.language";
    internal const string HiddenConnectionsKey = "explorer.hidden_connections";
    internal const string GroupsKey = "explorer.groups";
    internal const string HiddenGroupsKey = "explorer.hidden_groups";

    public async Task<Result<AppearanceSettingsDto>> GetAsync(CancellationToken cancellationToken)
    {
        var defaults = AppearanceSettingsDto.Default;
        var theme = await ReadAsync(ThemeKey, cancellationToken).ConfigureAwait(false);
        var settings = new AppearanceSettingsDto(
            theme ?? defaults.Theme,
            await ReadFlagAsync(NavigatorKey, defaults.ShowNavigator, cancellationToken).ConfigureAwait(false),
            await ReadFlagAsync(ToolbarKey, defaults.ShowToolbar, cancellationToken).ConfigureAwait(false),
            await ReadFlagAsync(StatusBarKey, defaults.ShowStatusBar, cancellationToken).ConfigureAwait(false),
            await ReadAsync(LanguageKey, cancellationToken).ConfigureAwait(false) ?? defaults.Language);
        return settings.IsValid ? settings : defaults;
    }

    public async Task<Result<Unit>> SaveAsync(AppearanceSettingsDto settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.IsValid)
        {
            return Error.Validation("appearance.settings_invalid", "The theme or the language is not a known value.");
        }

        foreach (var (key, value) in new[]
        {
            (ThemeKey, settings.Theme),
            (NavigatorKey, settings.ShowNavigator.ToString()),
            (ToolbarKey, settings.ShowToolbar.ToString()),
            (StatusBarKey, settings.ShowStatusBar.ToString()),
            (LanguageKey, settings.Language),
        })
        {
            var saved = await preferences.SetAsync(key, value, cancellationToken).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                return saved;
            }
        }

        return Unit.Value;
    }

    public async Task<Result<IReadOnlyList<Guid>>> GetHiddenConnectionsAsync(CancellationToken cancellationToken)
    {
        var text = await ReadAsync(HiddenConnectionsKey, cancellationToken).ConfigureAwait(false) ?? string.Empty;
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => Guid.TryParse(part, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToArray();
    }

    public Task<Result<Unit>> SaveHiddenConnectionsAsync(IReadOnlyList<Guid> connectionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connectionIds);
        return preferences.SetAsync(HiddenConnectionsKey, string.Join(',', connectionIds), cancellationToken);
    }

    public Task<Result<IReadOnlyList<string>>> GetGroupsAsync(CancellationToken cancellationToken) =>
        ReadNamesAsync(GroupsKey, cancellationToken);

    public Task<Result<Unit>> SaveGroupsAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken) =>
        SaveNamesAsync(GroupsKey, groups, cancellationToken);

    public Task<Result<IReadOnlyList<string>>> GetHiddenGroupsAsync(CancellationToken cancellationToken) =>
        ReadNamesAsync(HiddenGroupsKey, cancellationToken);

    public Task<Result<Unit>> SaveHiddenGroupsAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken) =>
        SaveNamesAsync(HiddenGroupsKey, groups, cancellationToken);

    private async Task<Result<IReadOnlyList<string>>> ReadNamesAsync(string key, CancellationToken cancellationToken)
    {
        var text = await ReadAsync(key, cancellationToken).ConfigureAwait(false);
        try
        {
            var stored = text is null ? null : JsonSerializer.Deserialize<string?[]>(text);
            return (stored ?? []).OfType<string>().Where(g => !string.IsNullOrWhiteSpace(g)).ToArray();
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    private Task<Result<Unit>> SaveNamesAsync(string key, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);
        return preferences.SetAsync(key, JsonSerializer.Serialize(names), cancellationToken);
    }

    private async Task<string?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(key, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess ? read.Value : null;
    }

    private async Task<bool> ReadFlagAsync(string key, bool fallback, CancellationToken cancellationToken) =>
        bool.TryParse(await ReadAsync(key, cancellationToken).ConfigureAwait(false), out var value) ? value : fallback;
}
