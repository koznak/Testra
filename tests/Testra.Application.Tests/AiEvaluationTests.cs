using System.Text.Json;
using NSubstitute;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Entities;
using Env = Testra.Domain.Entities.Environment;

namespace Testra.Application.Tests;

// Fixed provider replies test the local safety and execution boundary, not the intelligence of a model.
public class AiEvaluationTests
{
    private const string Marker = "SYNTHETIC_SECRET_ONLY";
    private const string Goal = "Read https://example.test/orders/42";
    private const string Valid = """{"steps":[{"method":"GET","url":"https://example.test/orders/42"}]}""";
    private readonly Guid _environment = Guid.NewGuid();
    private readonly IWorkspaceRepository _workspace = Substitute.For<IWorkspaceRepository>();
    private readonly IEnvironmentRepository _environments = Substitute.For<IEnvironmentRepository>();
    private readonly ILanguageModelClient _client = Substitute.For<ILanguageModelClient>();

    public AiEvaluationTests()
    {
        _workspace.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new AppSettings
        {
            LlmBaseUrl = "http://localhost:1234/v1", LlmModel = "fixture"
        });
        _environments.GetByIdAsync(_environment, Arg.Any<CancellationToken>()).Returns(new Env
        {
            Variables = [new() { Key = "baseUrl", Value = Marker }, new() { Key = "disabled", IsEnabled = false }]
        });
    }

    private DraftScenarioHandler Handler(IAiProvider? provider = null, AiRollout? rollout = null) =>
        new(provider ?? new ChatCompletionAdapter(_client), rollout ?? new AiRollout(),
            _workspace, _environments, Substitute.For<ISecretProtector>());

    [Fact]
    public async Task Rollout_can_exclude_names_independently()
    {
        Assert.Equal(new AiRollout(), AiRollout.Read(_ => null));
        var flags = AiRollout.Read(name => name == "TESTRA_AI_VARIABLE_NAMES" ? "0" : null);
        Reply(Valid);
        var result = await Handler(rollout: flags).HandleAsync(new(Goal, _environment));
        Assert.True(result.Succeeded);
        Assert.Empty(_environments.ReceivedCalls());
        Assert.DoesNotContain("baseUrl", (string)Assert.Single(_client.ReceivedCalls()).GetArguments()[4]!);
    }

    private sealed class Deltas : List<AiDelta>, IProgress<AiDelta>
    {
        public void Report(AiDelta value) => Add(value);
    }

    private sealed class StreamingFixture(Action? afterDelta = null) : IAiProvider
    {
        public AiCapabilities Capabilities { get; } = new(true);

        public Task<AiCompletion> CompleteAsync(AiRequest request, string? apiKey,
            IProgress<AiDelta>? progress, CancellationToken cancellationToken)
        {
            progress?.Report(new AiDelta(Valid[..10]));
            afterDelta?.Invoke();
            // Deliberately simulate a provider that ignores cancellation.
            return Task.FromResult(new AiCompletion(Valid));
        }
    }

    [Fact]
    public async Task Streaming_and_legacy_adapters_yield_the_same_plan_and_ignore_late_results()
    {
        Reply(Valid);
        var legacy = await Handler().HandleAsync(new(Goal, null));
        var progress = new Deltas();
        var streamed = await Handler(new StreamingFixture()).HandleAsync(new(Goal, null, progress));
        Assert.Equal(Valid[..10], Assert.Single(progress).Text);
        Assert.Equal(ScenarioFile.Write(legacy.Value!.Plan), ScenarioFile.Write(streamed.Value!.Plan));
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Handler(new StreamingFixture(stop.Cancel)).HandleAsync(new(Goal, null), stop.Token));
    }

    private void Reply(string output)
    {
        _client.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(output);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("PUT")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task Draft_round_trips_without_provider(string method)
    {
        Reply(Valid.Replace("GET", method));
        var result = await Handler().HandleAsync(new($"{method} https://example.test/orders/42", _environment));
        Assert.True(result.Succeeded, result.Error);
        var saved = ScenarioFile.Write(result.Value!.Plan);
        var step = Assert.Single(ScenarioFile.Read(saved).Value!.Steps);
        Assert.Equal(method, step.Method.ToString().ToUpperInvariant());
        Assert.Equal("https://example.test/orders/42", step.Url);
    }

    [Theory]
    [InlineData("")]
    [InlineData("partial {")]
    [InlineData("{}")]
    [InlineData("""{"steps":null}""")]
    [InlineData("""{"steps":[]}""")]
    [InlineData("""{"steps":[1]}""")]
    [InlineData("""{"steps":[{}]}""")]
    [InlineData("""{"steps":[{"method":"INVALID","url":"https://example.test"}]}""")]
    [InlineData("""{"steps":[{"url":"https://example.test","captures":[{}]}]}""")]
    [InlineData("""{"steps":[{"url":"https://example.test","assertions":[{"kind":"custom"}]}]}""")]
    public async Task Unusable_reply_cannot_replace_plan(string reply)
    {
        Reply(reply);
        var result = await Handler().HandleAsync(new(Goal, _environment));
        Assert.False(result.Succeeded);
        Assert.Null(result.Value);
    }

    [Theory]
    [InlineData("status", "200", null, true)]
    [InlineData("status", "201", null, false)]
    [InlineData("statusClass", "2xx", null, true)]
    [InlineData("jsonEquals", "42", "$.id", true)]
    [InlineData("jsonEquals", "7", "$.customerId", false)]
    [InlineData("jsonEquals", "7", "$.customer.id", true)]
    [InlineData("jsonEquals", "8", "$.customer.id", false)]
    [InlineData("bodyContains", "missing", null, false)]
    [InlineData("durationUnder", "100", null, false)]
    [InlineData("durationUnder", "101", null, true)]
    public async Task Evaluate_proposed_checks_against_known_evidence(string kind, string expected, string? path, bool passes)
    {
        var step = new { method = "GET", url = "https://example.test/orders/42", assertions = new[] { new { kind, expected, path } } };
        Reply(JsonSerializer.Serialize(new { steps = new[] { step } }));
        var result = await Handler().HandleAsync(new(Goal, _environment));
        var checks = Assert.Single(result.Value!.Plan.Steps).Assertions;
        var outcome = Assert.Single(ScenarioAssertionEvaluator.Evaluate(checks, 200, 100,
            """{"id":42,"customer":{"id":7}}""", []));
        Assert.Equal(passes, outcome.Passed);
        if (!passes) Assert.False(string.IsNullOrWhiteSpace(outcome.Text));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_selected_enabled_variable_names_can_leave_workspace(bool selected)
    {
        Reply(Valid);
        await Handler().HandleAsync(new(Goal, selected ? _environment : null));
        var args = Assert.Single(_client.ReceivedCalls()).GetArguments();
        var prompt = Assert.IsType<string>(args[4]);
        Assert.DoesNotContain(Marker, prompt);
        Assert.DoesNotContain("disabled", prompt);
        Assert.Equal(selected, prompt.Contains("baseUrl"));
    }

    [Fact]
    public async Task Cancellation_reaches_provider()
    {
        using var stop = new CancellationTokenSource();
        _client.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
            {
                stop.Cancel();
                return Task.FromCanceled<string>(call.Arg<CancellationToken>());
            });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Handler().HandleAsync(new(Goal, null), stop.Token));
    }
}
