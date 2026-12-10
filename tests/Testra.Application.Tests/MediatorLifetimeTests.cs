using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Common;
using Testra.Application.Features.Collections;
using Testra.Application.Features.Settings;

namespace Testra.Application.Tests;

/// <summary>
/// Regression tests for the "window goes Not Responding" bug.
/// The mediator used to be a singleton that resolved scoped dependencies from
/// the root provider, so a single DbContext (not thread-safe, with an unbounded
/// change tracker) was shared by every operation for the lifetime of the app.
/// </summary>
public class MediatorLifetimeTests
{
    private static ServiceProvider BuildProvider(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        DependencyInjection.AddApplication(services);

        // Stubs so handler graphs can be constructed without the infrastructure layer.
        services.AddSingleton(Substitute.For<ICollectionRepository>());
        services.AddSingleton(Substitute.For<IEnvironmentRepository>());
        services.AddSingleton(Substitute.For<IHistoryRepository>());
        services.AddSingleton(Substitute.For<IWorkspaceRepository>());
        var secrets = Substitute.For<ISecretProtector>();
        secrets.Protect(Arg.Any<string>()).Returns(call => call.Arg<string>());
        secrets.Unprotect(Arg.Any<string>()).Returns(call => call.Arg<string>());
        services.AddSingleton(secrets);
        services.AddSingleton(Substitute.For<ILanguageModelClient>());

        configure?.Invoke(services);

        // ValidateScopes makes resolving a scoped service from the root provider
        // an error, which is exactly the old singleton-mediator failure mode.
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true
        });
    }

    [Fact]
    public async Task SendAsync_ResolvesScopedDependencies_WithoutRootScopeViolation()
    {
        using var provider = BuildProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        var result = await mediator.SendAsync(new GetCollectionsQuery(Guid.NewGuid()));

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task SendAsync_CreatesFreshScopePerRequest()
    {
        var scopes = 0;

        using var provider = BuildProvider(services =>
        {
            services.AddScoped(_ =>
            {
                Interlocked.Increment(ref scopes);
                return new ScopedProbe();
            });

            services.AddTransient<
                IRequestHandler<ScopedPing, Result<string>>,
                ScopedPingHandler>();
        });

        var mediator = provider.GetRequiredService<IMediator>();

        for (var i = 0; i < 5; i++)
        {
            var result = await mediator.SendAsync(new ScopedPing());
            result.Value.Should().Be("pong");
        }

        scopes.Should().Be(5, "every request must get an isolated scope (and DbContext)");
    }

    [Fact]
    public async Task SendAsync_DoesNotRunHandlerOnCallingThread()
    {
        // The SQLite EF provider is synchronous under the hood. If handlers ran
        // inline, every query would block the thread that called SendAsync — the
        // UI thread — and the window would stop responding.
        var callerThread = Environment.CurrentManagedThreadId;

        using var provider = BuildProvider(services =>
        {
            services.AddTransient<
                IRequestHandler<ThreadProbe, Result<int>>,
                ThreadProbeHandler>();
        });

        var mediator = provider.GetRequiredService<IMediator>();
        var result = await mediator.SendAsync(new ThreadProbe());

        result.Value.Should().NotBe(callerThread, "handler work must be offloaded off the UI thread");
    }

    [Fact]
    public async Task SendAsync_PropagatesHandlerResult()
    {
        using var provider = BuildProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        var result = await mediator.SendAsync(new SaveSettingsCommand("Light", 0, true, 1024, true, "", "", ""));

        result.Succeeded.Should().BeFalse();
        result.Error.Should().NotBeNullOrWhiteSpace();
    }

    private sealed record ScopedPing : IRequest<Result<string>>;

    private sealed record ThreadProbe : IRequest<Result<int>>;

    private sealed class ThreadProbeHandler : IRequestHandler<ThreadProbe, Result<int>>
    {
        public Task<Result<int>> HandleAsync(ThreadProbe request, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Environment.CurrentManagedThreadId));
    }

    private sealed class ScopedProbe;

    private sealed class ScopedPingHandler(ScopedProbe probe) : IRequestHandler<ScopedPing, Result<string>>
    {
        public Task<Result<string>> HandleAsync(ScopedPing request, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(probe is null ? "leaked" : "pong"));
    }
}
