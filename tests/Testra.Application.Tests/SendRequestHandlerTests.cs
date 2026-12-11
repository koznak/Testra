using FluentAssertions;
using NSubstitute;
using Testra.Application.Abstractions.Http;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;
using Testra.Application.Features.Requests;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Domain.Services;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Tests;

public class SendRequestHandlerTests
{
    [Fact]
    public async Task HandleAsync_ResolvesVariablesAppliesAuthAndWritesHistory()
    {
        var executor = Substitute.For<IHttpRequestExecutor>();
        var history = Substitute.For<IHistoryRepository>();
        var environments = Substitute.For<IEnvironmentRepository>();
        var collections = Substitute.For<ICollectionRepository>();
        var workspaces = Substitute.For<IWorkspaceRepository>();
        var clock = Substitute.For<IClock>();
        var secrets = Substitute.For<ISecretProtector>();
        secrets.Unprotect("encrypted").Returns("tok");

        clock.UtcNow.Returns(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        workspaces.GetSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new AppSettings { RequestTimeoutSeconds = 30, ValidateSsl = true, MaxResponseBodyBytes = 1_000_000 });
        workspaces.GetGlobalVariablesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        environments.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new Domain.Entities.Environment
        {
            Variables =
            [
                new Variable { Key = "host", Value = "example.com", IsEnabled = true },
                new Variable { Key = "token", Value = "encrypted", IsEnabled = true, IsSecret = true }
            ]
        });

        HttpExecutionRequest? captured = null;
        executor.ExecuteAsync(Arg.Any<HttpExecutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                captured = ci.Arg<HttpExecutionRequest>();
                return new HttpExecutionResult
                {
                    Succeeded = true,
                    StatusCode = 200,
                    StatusReason = "OK",
                    Body = "{\"ok\":true}",
                    DurationMs = 12,
                    SizeBytes = 11,
                    Headers = []
                };
            });

        var handler = new SendRequestHandler(
            executor, history, environments, collections, workspaces, clock,
            new VariableResolver(), new AuthApplicator(), secrets);

        var envId = Guid.NewGuid();
        var result = await handler.HandleAsync(new SendRequestCommand(
            Guid.NewGuid(),
            null,
            "Sample",
            null,
            envId,
            HttpMethodType.Get,
            "https://{{host}}/ping?key=private-query",
            [],
            [new KeyValuePairItem { Key = "X-Private", Value = "private-header", Enabled = true }],
            new RequestBody { RawContent = "private-body" },
            new RequestAuth { Type = AuthType.Bearer, BearerToken = "{{token}}" }));

        result.Succeeded.Should().BeTrue();
        result.Value!.StatusCode.Should().Be(200);
        captured!.Url.Should().Be("https://example.com/ping?key=private-query");
        captured.Headers.Should().Contain(h => h.Key == "Authorization" && h.Value == "Bearer tok");
        await history.Received(1).AddAsync(Arg.Is<HistoryEntry>(entry =>
            entry.Url == "https://{{host}}/ping" &&
            entry.RequestSnapshotJson == "{\"Url\":\"https://{{host}}/ping\"}"),
            Arg.Any<CancellationToken>());
    }
}
