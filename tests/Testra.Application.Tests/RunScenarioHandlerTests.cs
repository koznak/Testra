using Testra.Domain.Entities;
using Testra.Application.Abstractions.Security;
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
    public async Task Runs_nested_collection_in_saved_order_beyond_scenario_limit()
    {
        var collection = new Collection();
        var folder = new Folder { SortOrder = 1 };
        collection.Folders.Add(folder);
        collection.Requests.Add(new ApiRequest { Url = "https://example.test/last", SortOrder = 2 });
        for (int i = 9; i >= 1; i--)
            collection.Requests.Add(new ApiRequest { Url = $"https://example.test/{i}", FolderId = folder.Id, SortOrder = i });
        var secrets = Substitute.For<ISecretProtector>();
        var run = CollectionRun.Create(collection, secrets);
        run.Plan.Steps.First().Url.Should().EndWith("/1");
        run.Plan.Steps.Last().Url.Should().EndWith("/last");
        CollectionRun.Create(collection, secrets, folder.Id).Requests.Should().HaveCount(9);
        var mediator = Substitute.For<IMediator>();
        mediator.SendAsync(Arg.Any<SendRequestCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success(Response(404, "{}"))));
        var result = await new RunScenarioHandler(mediator).HandleAsync(
            new RunScenarioCommand(Guid.NewGuid(), null, run.Plan, Collection: run));
        result.Value!.Steps.Should().HaveCount(10).And.OnlyContain(s => !s.Passed);
    }

    [Fact]
    public void Iteration_data_handles_quoted_csv_and_rejects_ambiguous_keys()
    {
        IterationData.Read("city,id\n\"A,B\",7", true).Single()[0].Value.Should().Be("A,B");
        Assert.Throws<InvalidDataException>(() => IterationData.Read("id,ID\n1,2", true));
        Assert.Throws<InvalidDataException>(() => IterationData.Read("[]", false));
    }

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
        Assert.Contains("userId · captured in step 1", result.Value.Steps[1].Evidence!.Sources);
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

    [Fact]
    public async Task HandleAsync_ReportsEachStepAsItStartsAndFinishes()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.SendAsync(Arg.Any<SendRequestCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var command = call.Arg<SendRequestCommand>();
                var body = command.Url.Contains("second", StringComparison.Ordinal) ? """{"ok":false}""" : """{"ok":true}""";
                return Task.FromResult(Result.Success(Response(200, body)));
            });

        var handler = new RunScenarioHandler(mediator);
        var progress = new RecordingProgress();
        var plan = new ScenarioPlan(
        [
            new ScenarioStep("First", HttpMethodType.Get, "https://example.test/first", [], [], "", [], []),
            new ScenarioStep("Second", HttpMethodType.Get, "https://example.test/second", [], [], "", [], [])
        ]);

        var result = await handler.HandleAsync(new RunScenarioCommand(Guid.NewGuid(), null, plan, progress));

        result.Succeeded.Should().BeTrue();
        progress.Updates.Select(update => (update.Index, update.Count, update.Result is not null)).Should().Equal(
            (0, 2, false),
            (0, 2, true),
            (1, 2, false),
            (1, 2, true));
        progress.Updates[1].Result!.Name.Should().Be("First");
        progress.Updates[3].Result!.Name.Should().Be("Second");
    }

    [Fact]
    public async Task HandleAsync_DoesNotSendTheNextRequestWhenCancelled()
    {
        var mediator = Substitute.For<IMediator>();
        var calls = 0;
        var cts = new CancellationTokenSource();
        mediator.SendAsync(Arg.Any<SendRequestCommand>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                calls++;
                cts.Cancel();
                return Task.FromResult(Result.Success(Response(200, "{}")));
            });

        var handler = new RunScenarioHandler(mediator);
        var step = new ScenarioStep("Ping", HttpMethodType.Get, "https://example.test/ping", [], [], "", [], []);
        var act = () => handler.HandleAsync(
            new RunScenarioCommand(Guid.NewGuid(), null, new ScenarioPlan([step, step])),
            cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        calls.Should().Be(1);
    }

    private sealed class RecordingProgress : IProgress<ScenarioStepUpdate>
    {
        public List<ScenarioStepUpdate> Updates { get; } = [];

        public void Report(ScenarioStepUpdate value) => Updates.Add(value);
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
