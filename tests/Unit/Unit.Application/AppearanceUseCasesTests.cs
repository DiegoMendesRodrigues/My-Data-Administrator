using MyDataAdministrator.Application.Appearance;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The theme and the visible bars of the window (Arquivo, Preferências).</summary>
public sealed class AppearanceUseCasesTests
{
    private readonly InMemoryPreferenceRepository _preferences = new();

    private AppearanceUseCases Create() => new(_preferences);

    [Fact]
    public async Task Without_saved_values_the_defaults_follow_the_system_with_everything_visible()
    {
        var result = await Create().GetAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(AppearanceSettingsDto.Default, result.Value);
        Assert.Equal("system", result.Value.Theme);
    }

    [Fact]
    public async Task Saved_values_come_back()
    {
        var saved = await Create().SaveAsync(new AppearanceSettingsDto("dark", false, true, false), TestContext.Current.CancellationToken);
        Assert.True(saved.IsSuccess);

        var result = await Create().GetAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new AppearanceSettingsDto("dark", false, true, false), result.Value);
    }

    [Fact]
    public async Task An_unknown_theme_is_refused_and_nothing_is_saved()
    {
        var saved = await Create().SaveAsync(new AppearanceSettingsDto("neon", true, true, true), TestContext.Current.CancellationToken);

        Assert.True(saved.IsFailure);
        Assert.Empty(_preferences.Values);
    }

    [Fact]
    public async Task A_stored_theme_that_is_not_valid_falls_back_to_the_default()
    {
        _preferences.Values[AppearanceUseCases.ThemeKey] = "neon";

        var result = await Create().GetAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppearanceSettingsDto.Default, result.Value);
    }
}
