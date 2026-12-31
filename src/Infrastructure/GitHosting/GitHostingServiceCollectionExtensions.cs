using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.GitHosting;
using MyDataAdministrator.Application.Abstractions.Updates;

namespace MyDataAdministrator.Infrastructure.GitHosting;

/// <summary>Registration of the GitHub adapter (ADR-MDA-105).</summary>
public static class GitHostingServiceCollectionExtensions
{
    /// <summary>Adds the client of the API of GitHub.com.</summary>
    public static IServiceCollection AddMdaGitHosting(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IGitHostingClient>(_ => new GitHubApiClient(GitHubApiClient.CreateHandler()));
        services.AddSingleton<IReleaseFeed>(_ => new ReleaseFeedClient(GitHubApiClient.CreateHandler()));
        return services;
    }
}
