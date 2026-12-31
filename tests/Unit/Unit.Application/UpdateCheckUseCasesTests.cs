using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Updates;
using MyDataAdministrator.Application.Updates;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class UpdateCheckUseCasesTests
{
    private readonly Preferences _preferences = new();
    private readonly Feed _feed = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private UpdateCheckUseCases Create() => new(_preferences, _feed, TimeProvider.System);

    [Fact]
    public async Task OffByDefault_TheAutomaticCheckAsksNothing()
    {
        var result = await Create().FindNewerAsync("0.9.0", automatic: true, Cancel);

        Assert.Null(result.Value);
        Assert.Equal(0, _feed.Calls);
    }

    [Fact]
    public async Task TurnedOn_AsksOnceADay()
    {
        var useCases = Create();
        await useCases.SetEnabledAsync(true, Cancel);

        Assert.Equal("0.10.0", (await useCases.FindNewerAsync("0.9.0", automatic: true, Cancel)).Value);
        Assert.Null((await useCases.FindNewerAsync("0.9.0", automatic: true, Cancel)).Value);
        Assert.Equal(1, _feed.Calls);
    }

    [Theory]
    [InlineData("v0.10.0", "0.10.0")]
    [InlineData("v0.9.0", null)]
    [InlineData("v0.8.9", null)]
    [InlineData("v1.0.0-rc.1", null)]
    [InlineData("latest", null)]
    [InlineData(null, null)]
    public async Task ByUser_OffersOnlyANewerVersion(string? tag, string? expected)
    {
        _feed.Tag = tag;

        Assert.Equal(expected, (await Create().FindNewerAsync("0.9.0", automatic: false, Cancel)).Value);
    }

    private sealed class Feed : IReleaseFeed
    {
        public string? Tag { get; set; } = "v0.10.0";

        public int Calls { get; private set; }

        public Task<Result<string?>> GetLatestTagAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result<string?>.Success(Tag));
        }
    }

    private sealed class Preferences : IPreferenceRepository
    {
        private readonly Dictionary<string, string> _values = [];

        public Task<Result<string?>> GetAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(Result<string?>.Success(_values.GetValueOrDefault(key)));

        public Task<Result<Unit>> SetAsync(string key, string value, CancellationToken cancellationToken)
        {
            _values[key] = value;
            return Task.FromResult(Result.Success());
        }
    }
}
