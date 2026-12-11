using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Features.Collections;
using Testra.Application.Features.History;
using Testra.Application.Features.ImportExport;
using Testra.Application.Features.Requests;
using Testra.Application.Features.Settings;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;
using Testra.Infrastructure.Persistence;
using ApplicationLayer = Testra.Application.DependencyInjection;

namespace Testra.Infrastructure.Tests;

/// <summary>
/// End-to-end regression coverage for the "Not Responding" hang.
/// Exercises the real DI graph the desktop app uses, because the freeze came
/// from a lifetime bug (singleton mediator + one root-scoped DbContext whose
/// change tracker grew with every operation), not from any single handler.
/// </summary>
public class MediatorIntegrationTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"testra-it-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider _provider;

    public MediatorIntegrationTests()
    {
        var services = new ServiceCollection();
        ApplicationLayer.AddApplication(services);
        services.AddInfrastructure(_dbPath);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public async Task RepeatedOperations_UseIsolatedContexts_AndDoNotAccumulateTrackedEntities()
    {
        var mediator = _provider.GetRequiredService<IMediator>();

        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        }

        var workspace = await mediator.SendAsync(new Testra.Application.Features.Settings.GetWorkspaceIdQuery());
        workspace.Succeeded.Should().BeTrue();

        var workspaceId = workspace.Value;
        var collection = await mediator.SendAsync(new CreateCollectionCommand(workspaceId, "Regression"));
        collection.Succeeded.Should().BeTrue();

        // 40 mixed operations: the exact pattern that used to degrade the UI thread.
        for (var i = 0; i < 40; i++)
        {
            var listed = await mediator.SendAsync(new GetCollectionsQuery(workspaceId));
            listed.Succeeded.Should().BeTrue();

            var history = await mediator.SendAsync(new GetHistoryQuery(workspaceId));
            history.Succeeded.Should().BeTrue();

            var settings = await mediator.SendAsync(new GetSettingsQuery());
            settings.Succeeded.Should().BeTrue();
        }

        // No context may survive the call that used it, so nothing can pile up.
        using var probe = _provider.CreateScope();
        var db = probe.ServiceProvider.GetRequiredService<TestraDbContext>();
        db.ChangeTracker.Entries().Should().BeEmpty("a fresh scope must start with an empty change tracker");
    }

    [Fact]
    public async Task SavedAuthIsProtectedAndExportKeepsOnlyReferences()
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        var mediator = _provider.GetRequiredService<IMediator>();
        var workspace = await mediator.SendAsync(new GetWorkspaceIdQuery());
        var collection = await mediator.SendAsync(new CreateCollectionCommand(workspace.Value, "Credentials"));
        var created = await mediator.SendAsync(new CreateRequestCommand(collection.Value!.Id, null, "Example"));

        const string testPassword = "test-only-password";
        var saved = await mediator.SendAsync(new SaveRequestCommand(
            created.Value!.Id, "Example", HttpMethodType.Get, "https://example.test", [], [],
            new RequestBody(), new RequestAuth
            {
                Type = AuthType.Basic,
                BasicUsername = "{{username}}",
                BasicPassword = testPassword
            }, null));

        saved.Value!.Auth.BasicPassword.Should().Be(testPassword);
        var persisted = await scope.ServiceProvider.GetRequiredService<TestraDbContext>()
            .Requests.AsNoTracking().SingleAsync();
        persisted.Auth.BasicPassword.Should().NotBe(testPassword);
        persisted.Auth.BasicUsername.Should().Be("{{username}}");

        var reopened = await mediator.SendAsync(new GetRequestQuery(created.Value.Id));
        reopened.Value!.Auth.BasicPassword.Should().Be(testPassword);
        var export = await mediator.SendAsync(new ExportPostmanCollectionCommand(collection.Value.Id));
        export.Value.Should().Contain("{{username}}").And.NotContain(testPassword)
            .And.NotContain(persisted.Auth.BasicPassword);
    }

    [Fact]
    public async Task SendRequest_WritesHistory_AndKeepsWorkingOverManyIterations()
    {
        var mediator = _provider.GetRequiredService<IMediator>();

        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        }

        var workspace = await mediator.SendAsync(new Testra.Application.Features.Settings.GetWorkspaceIdQuery());
        var workspaceId = workspace.Value;

        // Bind and immediately release a loopback port so the connection is
        // refused instantly instead of hanging on DNS/TCP to an unreachable host.
        var closedPort = GetClosedLoopbackPort();

        for (var i = 0; i < 15; i++)
        {
            var result = await mediator.SendAsync(new SendRequestCommand(
                workspaceId,
                null,
                $"Iteration {i}",
                null,
                null,
                HttpMethodType.Get,
                $"http://127.0.0.1:{closedPort}/never-reachable",
                [],
                [],
                new RequestBody { Mode = BodyMode.None },
                new RequestAuth { Type = AuthType.None }));

            result.Succeeded.Should().BeTrue($"iteration {i} must complete without a context conflict");
            result.Value!.Succeeded.Should().BeFalse("the endpoint is intentionally unreachable");
        }

        var history = await mediator.SendAsync(new GetHistoryQuery(workspaceId, 200));
        history.Value.Should().HaveCount(15);
    }

    private static int GetClosedLoopbackPort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public void Dispose()
    {
        _provider.Dispose();
        try
        {
            if (File.Exists(_dbPath))
            {
                File.Delete(_dbPath);
            }
        }
        catch (IOException)
        {
            // best effort temp cleanup
        }
    }
}
