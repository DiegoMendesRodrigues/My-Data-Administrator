using Microsoft.Extensions.DependencyInjection;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>
/// Runs a use case in its own DI scope, so each user action gets fresh scoped services (database
/// context, unit of work) and view models never hold scoped services themselves.
/// </summary>
public interface IUseCaseRunner
{
    /// <summary>Resolves <typeparamref name="TUseCase"/> in a new scope and runs <paramref name="action"/>.</summary>
    Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
        where TUseCase : notnull;
}

/// <summary><see cref="IUseCaseRunner"/> backed by <see cref="IServiceScopeFactory"/>.</summary>
public sealed class ScopedUseCaseRunner(IServiceScopeFactory scopes) : IUseCaseRunner
{
    /// <inheritdoc />
    public async Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
        where TUseCase : notnull
    {
        ArgumentNullException.ThrowIfNull(action);

        await using var scope = scopes.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TUseCase>());
    }
}
