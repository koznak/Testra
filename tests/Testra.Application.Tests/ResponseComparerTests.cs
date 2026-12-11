using Testra.Application.Features.Responses;
using Testra.Application.Features.Scenarios;

namespace Testra.Application.Tests;

public sealed class ResponseComparerTests
{
    [Fact]
    public void IgnoresObjectOrderAndTimestampAndProducesRunnableAssertion()
    {
        var baseline = new ResponseSnapshot(200, """{"status":"ready","timestamp":1,"items":[1,2]}""", false, []);
        var current = new ResponseSnapshot(200, """{"timestamp":2,"items":[2,1],"status":"pending"}""", false, []);
        var result = ResponseComparer.Compare(baseline, current, new HashSet<string> { "$.timestamp" }, []);
        Assert.Equal(3, result.Differences.Count);
        var assertion = result.Differences.Single(d => d.Path == "$.status").Assertion!;
        Assert.True(Assert.Single(ScenarioAssertionEvaluator.Evaluate([assertion], 200, 1, baseline.Body, [])).Passed);
        Assert.False(Assert.Single(ScenarioAssertionEvaluator.Evaluate([assertion], 200, 1, current.Body, [])).Passed);
    }

    [Fact]
    public void TruncatedBodyIsNotCompared()
    {
        var baseline = new ResponseSnapshot(200, """{"value":1}""", false, []);
        var current = new ResponseSnapshot(404, """{"value":2}""", true, []);
        var result = ResponseComparer.Compare(baseline, current, new HashSet<string>(), []);
        Assert.Equal("Status", Assert.Single(result.Differences).Path);
        Assert.Contains("truncated", result.Note);
    }
}
