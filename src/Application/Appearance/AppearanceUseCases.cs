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

    public async Task<Result<AppearanceSettingsDto>> GetAsync(CancellationToken cancellationToken)
    {
        var defaults = AppearanceSettingsDto.Default;
        var theme = await ReadAsync(ThemeKey, cancellationToken).ConfigureAwait(false);
        var settings = new AppearanceSettingsDto(
            theme ?? defaults.Theme,
            await ReadFlagAsync(NavigatorKey, defaults.ShowNavigator, cancellationToken).ConfigureAwait(false),
            await ReadFlagAsync(ToolbarKey, defaults.ShowToolbar, cancellationToken).ConfigureAwait(false),
            await ReadFlagAsync(StatusBarKey, defaults.ShowStatusBar, cancellationToken).ConfigureAwait(false));
        return settings.IsValid ? settings : defaults;
    }

    public async Task<Result<Unit>> SaveAsync(AppearanceSettingsDto settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.IsValid)
        {
            return Error.Validation("appearance.theme_invalid", "The theme must be system, light or dark.");
        }

        foreach (var (key, value) in new[]
        {
            (ThemeKey, settings.Theme),
            (NavigatorKey, settings.ShowNavigator.ToString()),
            (ToolbarKey, settings.ShowToolbar.ToString()),
            (StatusBarKey, settings.ShowStatusBar.ToString()),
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

    private async Task<string?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var read = await preferences.GetAsync(key, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess ? read.Value : null;
    }

    private async Task<bool> ReadFlagAsync(string key, bool fallback, CancellationToken cancellationToken) =>
        bool.TryParse(await ReadAsync(key, cancellationToken).ConfigureAwait(false), out var value) ? value : fallback;
}
