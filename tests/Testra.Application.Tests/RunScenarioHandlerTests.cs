using FluentAssertions;
using NSubstitute;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Application.Features.Requests;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class RunScenarioHandlerTests
{
    [Fact]
    public async Task HandleAsync_ContinuesAfterAFailedAssertion_AndSubstitutesCaptures()
    {
        var mediator = Substitute.For<IMediator>();
        var sent = new List<SendRequestCommand>();
        mediator.SendAsync(Arg.Any<SendRequestCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var command = call.Arg<SendRequestCommand>();
                sent.Add(command);
                var body = sent.Count == 1 ? """{"id":"abc"}""" : """{"id":"abc","name":"Ada"}""";
                var status = sent.Count == 1 ? 201 : 200;
                return Task.FromResult(Result.Success(Response(status, body)));
            });

        var handler = new RunScenarioHandler(mediator);
        var plan = new ScenarioPlan(
        [
            new ScenarioStep(
                "Create",
                HttpMethodType.Post,
                "https://example.test/users",
                [],
                [],
                """{"name":"Ada"}""",
                [new ScenarioAssertion(ScenarioAssertionKind.Status, "200", null, null)],
                [new ScenarioCapture("$.id", "userId")]),
            new ScenarioStep(
                "Read",
                HttpMethodType.Get,
                "https://example.test/users/{{userId}}",
                [],
                [],
                "",
                [new ScenarioAssertion(ScenarioAssertionKind.JsonEquals, "Ada", null, "$.name")],
                [])
        ]);

        var result = await handler.HandleAsync(new RunScenarioCommand(Guid.NewGuid(), null, plan));

        result.Succeeded.Should().BeTrue();
        result.Value!.Steps.Should().HaveCount(2);
        result.Value.Steps[0].Passed.Should().BeFalse();
        result.Value.Steps[1].Passed.Should().BeTrue();
        result.Value.Summary.Should().Be("1 of 2 steps passed.");
        sent[1].Url.Should().Be("https://example.test/users/abc");
    }

    [Fact]
    public async Task HandleAsync_StopsWhenTheRequestDoesNotComplete()
    {
        var mediator = Substitute.For<IMediator>();
        var calls = 0;
        mediator.SendAsync(Arg.Any<SendRequestCommand>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                calls++;
                return Task.FromResult(Result.Success(new SendRequestResultDto(
                    false, null, null, [], "", null, 5, 0, "Connection refused", false, Guid.NewGuid())));
            });

        var handler = new RunScenarioHandler(mediator);
        var step = new ScenarioStep("Ping", HttpMethodType.Get, "https://example.test/ping", [], [], "", [], []);
        var result = await handler.HandleAsync(new RunScenarioCommand(Guid.NewGuid(), null, new ScenarioPlan([step, step])));

        result.Succeeded.Should().BeTrue();
        result.Value!.Steps.Should().ContainSingle();
        result.Value.Steps[0].TransportFailed.Should().BeTrue();
        result.Value.Summary.Should().Contain("Stopped after step 1");
        calls.Should().Be(1);
    }

    private static SendRequestResultDto Response(int status, string body) => new(
        true,
        status,
        "OK",
        [],
        body,
        "application/json",
        12,
        body.Length,
        null,
        false,
        Guid.NewGuid());
}
