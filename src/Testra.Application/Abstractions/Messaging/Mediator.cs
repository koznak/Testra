using Microsoft.Extensions.DependencyInjection;

namespace Testra.Application.Abstractions.Messaging;

/// <summary>
/// Lightweight mediator.
/// <para>
/// Each request runs in its own DI scope, so scoped dependencies (notably the
/// EF Core <c>DbContext</c>) are disposed after every call instead of being
/// cached for the process lifetime. A single long-lived context is not
/// thread-safe and its change tracker grows with every query, which used to
/// make each operation progressively slower.
/// </para>
/// <para>
/// Handlers are also invoked on the thread pool. The SQLite EF provider has no
/// real async I/O, so <c>ToListAsync</c> and friends execute synchronously on
/// the calling thread; running them inline would block the UI thread and make
/// the window unresponsive on every operation.
/// </para>
/// </summary>
public sealed class Mediator(IServiceScopeFactory scopeFactory) : IMediator
{
    public async Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
    {
        // Offload so synchronous provider work never lands on the UI thread.
        return await Task.Run(
            () => InvokeAsync<TResponse>(request, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<TResponse> InvokeAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken)
    {
        var requestType = request.GetType();
        var handlerType = typeof(IRequestHandler<,>).MakeGenericType(requestType, typeof(TResponse));

        await using var scope = scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService(handlerType);
        var method = handlerType.GetMethod(nameof(IRequestHandler<IRequest<TResponse>, TResponse>.HandleAsync))
            ?? throw new InvalidOperationException($"HandleAsync not found on {handlerType.Name}");

        var task = (Task<TResponse>)method.Invoke(handler, [request, cancellationToken])!;
        return await task.ConfigureAwait(false);
    }
}
