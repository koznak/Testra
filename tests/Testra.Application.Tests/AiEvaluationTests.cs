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
        var result = await Handler(rollout: flags).HandleAsync(Approved(Goal, _environment));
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
        var legacy = await Handler().HandleAsync(Approved(Goal, null));
        var progress = new Deltas();
        var streamed = await Handler(new StreamingFixture()).HandleAsync(Approved(Goal, null, progress));
        Assert.Equal(Valid[..10], Assert.Single(progress).Text);
        Assert.Equal(ScenarioFile.Write(legacy.Value!.Plan), ScenarioFile.Write(streamed.Value!.Plan));
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Handler(new StreamingFixture(stop.Cancel)).HandleAsync(Approved(Goal, null), stop.Token));
    }

    private static DraftScenarioCommand Approved(string goal, Guid? environment, IProgress<AiDelta>? progress = null) =>
        new(goal, environment, progress, (_, _) => Task.FromResult(DraftSharing.IncludeNames));

    [Fact]
    public async Task Review_can_cancel_or_decline_names_and_preview_matches_wire_prompt()
    {
        Reply(Valid);
        var handler = Handler();
        Assert.False((await handler.HandleAsync(new(Goal, _environment))).Succeeded);
        Assert.False((await handler.HandleAsync(new(Goal, _environment,
            Review: (_, _) => Task.FromResult(DraftSharing.Cancel)))).Succeeded);
        Assert.Empty(_client.ReceivedCalls());

        var goal = Goal + "?customer=" + Marker + "\nCookie: session=" + Marker +
            "\nAuthorization: Bearer " + Marker + "\n{\"nested\":{\"password\":\"" + Marker + "\"}}";
        AiRequest? preview = null;
        var result = await handler.HandleAsync(new(goal, _environment, Review: (context, _) =>
        {
            preview = context.DescriptionOnly;
            return Task.FromResult(DraftSharing.DescriptionOnly);
        }));
        Assert.True(result.Succeeded);
        Assert.NotNull(preview);
        Assert.DoesNotContain(Marker, preview.UserPrompt);
        Assert.Contains("[redacted]", preview.UserPrompt);
        Assert.DoesNotContain("baseUrl", preview.UserPrompt);
        var args = Assert.Single(_client.ReceivedCalls()).GetArguments();
        Assert.Equal(preview.SystemPrompt, args[3]);
        Assert.Equal(preview.UserPrompt, args[4]);
    }

    [Fact]
    public async Task Rejects_oversized_and_truncated_proposals_in_full()
    {
        const string step = """{"method":"GET","url":"https://example.test"}""";
        Reply("""{"steps":[""" + string.Join(",", Enumerable.Repeat(step, 9)) + "]}");
        var result = await Handler().HandleAsync(Approved(Goal, null));
        Assert.Null(result.Value);
        Assert.Contains("eight", result.Error);
        Reply(Valid + new string(' ', 256 * 1024));
        Assert.False((await Handler().HandleAsync(Approved(Goal, null))).Succeeded);
    }

    [Theory]
    [InlineData("""{"method":"GET","url":"https://example.test","oauthProfile":"unexpected"}""")]
    [InlineData("""{"method":"GET","method":"DELETE","url":"https://example.test"}""")]
    [InlineData("""{"method":"GET","url":"https://example.test","assertions":[{"kind":"status"}]}""")]
    [InlineData("""{"method":"GET","url":"https://example.test","headers":[{"key":"x","value":{}}]}""")]
    [InlineData("""{"method":"GET","url":"https://example.test","assertions":[{"kind":"jsonEquals","expected":"1"}]}""")]
    public async Task Rejects_ambiguous_or_unapproved_fields(string step)
    {
        Reply("""{"steps":[""" + step + "]}");
        Assert.False((await Handler().HandleAsync(Approved(Goal, null))).Succeeded);
    }

    [Fact]
    public async Task Request_and_response_are_separate_opt_ins_with_no_literal_values()
    {
        Reply(Valid);
        var evidence = DraftEvidence.Capture(Guid.NewGuid(), Domain.Enums.HttpMethodType.Post,
            "https://api.test/users?token=" + Marker, [],
            new Application.Features.Responses.ResponseSnapshot(201,
                """{"profile":{"name":"SYNTHETIC_SECRET_ONLY","active":true},"items":[{"id":77},{"other":1}]}""", false, []));
        DraftContext? preview = null;
        var result = await Handler().HandleAsync(new(Goal, null, Review: (context, _) =>
        {
            preview = context;
            return Task.FromResult(DraftSharing.DescriptionOnly | DraftSharing.Response);
        }, Evidence: evidence));
        Assert.True(result.Succeeded);
        Assert.NotNull(preview);
        Assert.DoesNotContain("api.test", preview.DescriptionOnly.UserPrompt);
        var route = preview.Select(DraftSharing.DescriptionOnly | DraftSharing.Request)!.UserPrompt;
        Assert.Contains("POST https://api.test/users", route);
        Assert.DoesNotContain(Marker, route);
        Assert.DoesNotContain("$.profile", route);
        var sent = (string)Assert.Single(_client.ReceivedCalls()).GetArguments()[4]!;
        Assert.Contains("$.profile.name", sent);
        Assert.Contains("$.items[0].id", sent);
        Assert.DoesNotContain("other", sent);
        Assert.DoesNotContain(Marker, sent);
        Assert.DoesNotContain("api.test", sent);
    }

    [Fact]
    public void Rejects_credential_urls_and_omits_large_response_fields()
    {
        var evidence = DraftEvidence.Capture(null, Domain.Enums.HttpMethodType.Get,
            "https://name:secret@example.test", [],
            new Application.Features.Responses.ResponseSnapshot(200, new string('x', 300000), false, []));
        Assert.Null(evidence.Request);
        Assert.Contains("omitted", evidence.Response);
    }

    [Fact]
    public async Task Contract_fields_exclude_examples_secrets_and_descriptions()
    {
        Reply(Valid);
        const string schema = """
            {"properties":{"id":{"type":"integer","example":73,"description":"SYNTHETIC_SECRET_ONLY"},
                           "secretToken":{"type":"string"}}}
            """;
        var evidence = DraftEvidence.Capture(Guid.NewGuid(), Domain.Enums.HttpMethodType.Get,
            "https://api.test", [new("200", "application/json", schema)], null);
        await Handler().HandleAsync(new(Goal, null, Review: (_, _) =>
            Task.FromResult(DraftSharing.DescriptionOnly | DraftSharing.Schema), Evidence: evidence));
        var prompt = (string)Assert.Single(_client.ReceivedCalls()).GetArguments()[4]!;
        Assert.Contains("id (integer)", prompt);
        Assert.DoesNotContain(Marker, prompt);
        Assert.DoesNotContain("73", prompt);
        Assert.DoesNotContain("secretToken", prompt);
    }

    [Fact]
    public async Task Oversize_draft_requires_explicit_part_selection()
    {
        const string step = """{"method":"GET","url":"https://example.test"}""";
        Reply("""{"steps":[""" + string.Join(",", Enumerable.Repeat(step, 9)) + "]}");
        var result = await Handler().HandleAsync(Approved(Goal, null) with
        {
            ChoosePart = (plans, _) => Task.FromResult<int?>(plans.Count == 2 ? 1 : null)
        });
        Assert.True(Assert.Single(result.Value!.Plan.Steps).RequiresApproval);
    }

    [Fact]
    public void Proposal_is_versioned_scoped_and_cannot_execute()
    {
        var json = """
            {"version":1,"answer":"Use POST","evidence":[1],"changes":[{"field":"method","value":"POST"}]}
            """;
        EvidenceRef[] sources = [new(1, "Request", "GET /orders")];
        Assert.True(AssistantHandler.Parse(json, AssistantIntent.Edit, sources).Succeeded);
        Assert.False(AssistantHandler.Parse(json, AssistantIntent.Ask, sources).Succeeded);
        Assert.False(AssistantHandler.Parse(json, AssistantIntent.Edit, []).Succeeded);
        Assert.False(AssistantHandler.Parse(json.Replace("method", "execute"), AssistantIntent.Edit, sources).Succeeded);
        Assert.False(AssistantHandler.Parse(json.Replace(":1,", ":2,"), AssistantIntent.Edit, sources).Succeeded);
    }

    [Fact]
    public void Workspace_rules_only_restrict_the_selected_workspace_and_fail_closed_on_invalid_policy()
    {
        var id = Guid.NewGuid();
        var policy = new WorkspaceAiPolicy(JsonSerializer.Serialize(new Dictionary<Guid, object>
        {
            [id] = new { allowEdits = false, allowGeneratedWrites = false, modelOrigins = "http://localhost:11434" }
        }));
        Assert.False(policy.For(id).AllowEdits);
        Assert.False(policy.For(id).AllowGeneratedWrites);
        Assert.False(policy.CanShare(id, "https://remote.test/v1"));
        Assert.True(policy.For(Guid.NewGuid()).AllowEdits);
        Assert.False(new WorkspaceAiPolicy("{").For(id).Enabled);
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
        var result = await Handler().HandleAsync(Approved($"{method} https://example.test/orders/42", _environment));
        Assert.True(result.Succeeded, result.Error);
        var saved = ScenarioFile.Write(result.Value!.Plan);
        var step = Assert.Single(ScenarioFile.Read(saved).Value!.Steps);
        Assert.True(step.RequiresApproval);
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
        var result = await Handler().HandleAsync(Approved(Goal, _environment));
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
        var result = await Handler().HandleAsync(Approved(Goal, _environment));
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
        await Handler().HandleAsync(Approved(Goal, selected ? _environment : null));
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
            Handler().HandleAsync(Approved(Goal, null), stop.Token));
    }
}
