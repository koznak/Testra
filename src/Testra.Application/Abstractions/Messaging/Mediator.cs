using Microsoft.Extensions.DependencyInjection;

namespace Testra.Application.Abstractions.Messaging;

public sealed class Mediator(IServiceProvider serviceProvider) : IMediator
{
    public Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        var requestType = request.GetType();
        var handlerType = typeof(IRequestHandler<,>).MakeGenericType(requestType, typeof(TResponse));
        var handler = serviceProvider.GetRequiredService(handlerType);
        var method = handlerType.GetMethod(nameof(IRequestHandler<IRequest<TResponse>, TResponse>.HandleAsync))
            ?? throw new InvalidOperationException($"HandleAsync not found on {handlerType.Name}");

        return (Task<TResponse>)method.Invoke(handler, [request, cancellationToken])!;
    }
}
