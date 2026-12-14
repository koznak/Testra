using System.Text.Json;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class RunSnapshotTests
{
    private static readonly ScenarioPlan Plan = new([new("Name", HttpMethodType.Get, "https://example.test",
        [], [], "", [new("status", "200", null, null)], [])]);

    private static RunSnapshot Run()
    {
        var step = new ScenarioStepResultDto("Name", "GET", "https://example.test", 200, 120,
            """{"id":"private-value","token":"sensitive"}""", true, false, [new("private-value", true)]);
        var run = RunSnapshot.Create(Guid.NewGuid(), Guid.NewGuid(), Plan, new([step], ""));
        Assert.False(run.Passed);
        return run with { Passed = true, Steps = [run.Steps[0] with { Origin = "A" }] };
    }

    [Fact]
    public void Compare_only_attributes_earlier_passes_from_matching_scope()
    {
        var prior = Run();
        var current = prior with { Id = Guid.NewGuid(), Passed = false,
            Steps = [prior.Steps[0] with { Passed = false, Status = 422, Checks = [false], Shape = [] }] };
        var text = current.Compare(prior, 0, true);
        Assert.Contains("200 → 422", text);
        Assert.Contains("check 1 passed → failed", text);
        Assert.Contains("$.id", text);
        var stored = JsonSerializer.Serialize(prior);
        Assert.DoesNotContain("private-value", stored);
        Assert.DoesNotContain("token", stored);
        Assert.DoesNotContain("example.test", stored);
        foreach (var invalid in new[] { prior with { Environment = null }, prior with { Workspace = Guid.NewGuid() },
            prior with { PlanKey = "other" }, prior with { Passed = false }, prior with { Completed = prior.Completed.AddHours(1) } })
            Assert.DoesNotContain("422", current.Compare(invalid, 0, false));
        var changed = prior with { Steps = [prior.Steps[0] with { Origin = "B" }] };
        Assert.DoesNotContain("422", current.Compare(changed, 0, false));
    }
}
