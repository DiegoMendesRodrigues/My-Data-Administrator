using Microsoft.Extensions.DependencyInjection;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>
/// Runs a use case in its own DI scope, so each user action gets fresh scoped services (database
/// context, unit of work) and view models never hold scoped services themselves.
/// </summary>
public interface IUseCaseRunner
{
    /// <summary>
    /// Resolves <typeparamref name="TUseCase"/> in a new scope and runs <paramref name="action"/> on the thread pool, so the
    /// action must not touch view model or editor state: read it before and pass values.
    /// </summary>
    Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
        where TUseCase : notnull;
}

/// <summary>
/// <see cref="IUseCaseRunner"/> backed by <see cref="IServiceScopeFactory"/>. The work leaves the calling (UI) thread: the SQLite
/// provider completes its asynchronous calls synchronously, and splitting, comparing and importing are plain CPU work, so
/// running in place would freeze the window for as long as they take.
/// </summary>
public sealed class ScopedUseCaseRunner(IServiceScopeFactory scopes) : IUseCaseRunner
{
    /// <inheritdoc />
    public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
        where TUseCase : notnull
    {
        ArgumentNullException.ThrowIfNull(action);

        return Task.Run(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<TUseCase>());
        });
    }
}
