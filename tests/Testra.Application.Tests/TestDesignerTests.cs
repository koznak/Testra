using Testra.Application.Features.Scenarios;
using Testra.Application.Features.Responses;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class TestDesignerTests
{
    private static readonly ScenarioStep Post = new("Create", HttpMethodType.Post, "https://example.test/items",
        [], [], """{"name":"Sample","size":5}""", [], []);

    [Fact]
    public void Documents_take_precedence_and_samples_are_optional()
    {
        var request = Post with { ResponseContracts = [new("201", "application/json", "{}")] };
        var cases = TestDesigner.Generate(request, new(201, """{"id":4,"token":"private"}""", false, []));
        Assert.Equal(EvidenceKind.Documented, Assert.Single(cases, c => c.Plan.Steps[0].Assertions.Any(a => a.Kind == "status")).Evidence.Kind);
        Assert.Contains(cases, c => c.Evidence.Location == "$.id" && c.Evidence.Kind == EvidenceKind.Observed);
        Assert.DoesNotContain(cases, c => c.Evidence.Location.Contains("token"));
        Assert.All(cases, c => Assert.True(ScenarioFile.Read(ScenarioFile.Write(c.Plan)).Succeeded));
    }

    [Fact]
    public void Negative_cases_are_inferred_and_writes_require_review()
    {
        var cases = TestDesigner.Generate(Post, null);
        Assert.All(cases, c => Assert.Equal(EvidenceKind.Inferred, c.Evidence.Kind));
        Assert.Equal(2, cases.Single(c => c.Group == "Duplicates").Plan.Steps.Count);
        Assert.Contains(cases, c => c.Group == "Missing fields" && !c.Plan.Steps[0].Body.Contains("name"));
        Assert.All(cases.SelectMany(c => c.Plan.Steps), s => Assert.True(s.RequiresApproval));
    }

    [Fact]
    public void Suite_round_trip_keeps_dependencies_and_omits_evidence()
    {
        var item = TestDesigner.Generate(Post, null).Single(c => c.Group == "Duplicates");
        var files = StudioSuite.Build([item, item]);
        var entry = Assert.Single(SuiteFile.Read(files["suite.json"]).Value!);
        var steps = StudioSuite.Reopen(files["suite.json"], entry.Path, files[entry.Path]).Steps;
        Assert.False(StudioSuite.IsLocalEntry("../other.testra.json"));
        Assert.False(StudioSuite.IsLocalEntry(@"C:\other.testra.json"));
        Assert.Equal(2, steps.Count);
        Assert.All(steps, s => Assert.True(s.RequiresApproval));
        Assert.DoesNotContain(item.Evidence.Reason, files[entry.Path]);
    }

    [Fact]
    public void Required_single_values_are_documented_but_examples_and_optional_fields_are_not()
    {
        var schema = """{"required":["state","id"],"properties":{"state":{"enum":["ready"]},"id":{"example":3},"note":{"const":"optional"}}}""";
        var cases = TestDesigner.Generate(Post with { ResponseContracts = [new("200", "application/json", schema)] }, null);
        var item = Assert.Single(cases, c => c.Plan.Steps[0].Assertions.Any(a => a.Kind == "jsonEquals"));
        Assert.Equal(EvidenceKind.Documented, item.Evidence.Kind);
        Assert.Equal("$.state", item.Plan.Steps[0].Assertions.Single().Path);
    }

    [Fact]
    public void Sampling_is_bounded()
    {
        var response = new ResponseSnapshot(200, """{"items":[{"id":1},{"id":2}]}""", false, []);
        Assert.Equal("$.items[0].id", Assert.Single(TestDesigner.Fields(response)).Path);
        Assert.Empty(TestDesigner.Fields(response with { Truncated = true }));
        Assert.Empty(TestDesigner.Fields(response with { Body = new string('a', 300000) }));
    }
}
