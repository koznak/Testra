using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class ScenarioFileTests
{
    [Fact]
    public void SavesAndReadsPlanWithTemplatesAndAssertions()
    {
        var step = new ScenarioStep(
            "Create", HttpMethodType.Post, "{{baseUrl}}/users",
            [new("tenant", "{{tenant}}")], [new("Authorization", "Bearer {{token}}")],
            "{\"name\":\"Ada\"}", [new(ScenarioAssertionKind.Status, "201", null, null)],
            [new("$.id", "userId")]);

        var result = ScenarioFile.Read(ScenarioFile.Write(new ScenarioPlan([step])));

        Assert.True(result.Succeeded, result.Error);
        var restored = Assert.Single(result.Value!.Steps);
        Assert.Equal(step.Url, restored.Url);
        Assert.Equal(step.Method, restored.Method);
        Assert.Equal(step.Body, restored.Body);
        Assert.Equal(step.Query.ToArray(), restored.Query.ToArray());
        Assert.Equal(step.Headers.ToArray(), restored.Headers.ToArray());
        Assert.Equal(step.Assertions.ToArray(), restored.Assertions.ToArray());
        Assert.Equal(step.Captures.ToArray(), restored.Captures.ToArray());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"version\":2,\"steps\":[]}")]
    [InlineData("{\"version\":1,\"steps\":[{}]}")]
    public void RejectsInvalidFiles(string json) => Assert.False(ScenarioFile.Read(json).Succeeded);
}
