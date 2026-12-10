using FluentAssertions;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class ScenarioPlanTests
{
    [Fact]
    public void Parse_ReadsFencedJson_AndCapsAtEightSteps()
    {
        var steps = string.Join(",", Enumerable.Range(1, 9).Select(i =>
            $$$"""{"name":"S{{{i}}}","method":"GET","url":"https://example.test/{{{i}}}","assertions":[{"kind":"status","expected":"200"}]}"""));
        var raw = "```json\n{\"steps\":[" + steps + "]}\n```";

        var parsed = ScenarioPlanParser.Parse(raw);

        parsed.Succeeded.Should().BeTrue();
        parsed.Value!.Truncated.Should().BeTrue();
        parsed.Value.Plan.Steps.Should().HaveCount(8);
        parsed.Value.Plan.Steps[0].Name.Should().Be("S1");
        parsed.Value.Plan.Steps[0].Method.Should().Be(HttpMethodType.Get);
        parsed.Value.Plan.Steps[0].Assertions.Should().ContainSingle(a => a.Kind == ScenarioAssertionKind.Status && a.Expected == "200");
    }

    [Fact]
    public void Parse_RejectsAnUnknownAssertion()
    {
        var raw = """{"steps":[{"method":"GET","url":"https://example.test","assertions":[{"kind":"scripts","expected":"1"}]}]}""";

        var parsed = ScenarioPlanParser.Parse(raw);

        parsed.Succeeded.Should().BeFalse();
        parsed.Error.Should().Contain("unknown assertion");
    }

    [Fact]
    public void EditorText_RoundTripsAssertionsCapturesAndHeaders()
    {
        var step = ScenarioPlanParser.FromEditor(
            "Create",
            "post",
            "https://example.test/users",
            "active: true",
            "Accept: application/json",
            """{"name":"Ada"}""",
            "status 201\njsonEquals $.id: 15\nheaderEquals Content-Type: application/json",
            "$.id -> userId");

        step.Succeeded.Should().BeTrue();
        var value = step.Value!;
        value.Method.Should().Be(HttpMethodType.Post);
        value.Query.Should().ContainSingle(p => p.Key == "active" && p.Value == "true");
        value.Headers.Should().ContainSingle(p => p.Key == "Accept");
        value.Assertions.Should().HaveCount(3);
        value.Assertions[1].Path.Should().Be("$.id");
        value.Assertions[1].Expected.Should().Be("15");
        value.Captures.Should().ContainSingle(c => c.Name == "userId" && c.Path == "$.id");

        ScenarioPlanParser.FormatAssertions(value.Assertions).Should().Contain("jsonEquals $.id: 15");
        ScenarioPlanParser.ParseAssertions("not an assertion").Succeeded.Should().BeFalse();
    }

    [Fact]
    public void Evaluator_ChecksStatusClassJsonPathAndLeavesUnknownPlaceholders()
    {
        const string body = """{"user":{"id":"abc"},"items":[{"name":"Ada"}]}""";

        ScenarioAssertionEvaluator.TryReadJsonPath(body, "$.user.id", out var id).Should().BeTrue();
        id.Should().Be("abc");
        ScenarioAssertionEvaluator.TryReadJsonPath(body, "$.items[0].name", out var name).Should().BeTrue();
        name.Should().Be("Ada");
        ScenarioAssertionEvaluator.TryReadJsonPath(body, "$.missing", out _).Should().BeFalse();

        var outcomes = ScenarioAssertionEvaluator.Evaluate(
            [
                new ScenarioAssertion(ScenarioAssertionKind.StatusClass, "2xx", null, null),
                new ScenarioAssertion(ScenarioAssertionKind.JsonEquals, "Ada", null, "$.items[0].name"),
                new ScenarioAssertion(ScenarioAssertionKind.DurationUnder, "50", null, null),
                new ScenarioAssertion(ScenarioAssertionKind.HeaderEquals, "application/json", "Content-Type", null)
            ],
            201,
            40,
            body,
            [("Content-Type", "application/json")]);

        outcomes.Should().OnlyContain(o => o.Passed);

        var captures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["userId"] = "abc" };
        ScenarioAssertionEvaluator.ApplyCaptures("https://example.test/users/{{userId}}?host={{host}}", captures)
            .Should().Be("https://example.test/users/abc?host={{host}}");
    }
}
