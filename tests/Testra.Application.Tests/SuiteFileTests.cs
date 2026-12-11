using Testra.Application.Features.Scenarios;

namespace Testra.Application.Tests;

public sealed class SuiteFileTests
{
    [Fact]
    public void ManifestPreservesOrderAndTags()
    {
        var suite = SuiteFile.Read("""
            {"version":1,"scenarios":[{"path":"smoke.testra.json","tags":["smoke"]},{"path":"second.testra.json"}]}
            """);
        Assert.True(suite.Succeeded);
        Assert.Equal("smoke", Assert.Single(suite.Value![0].Tags));
        Assert.Equal("second.testra.json", suite.Value[1].Path);
    }

    [Theory]
    [InlineData("""{"version":2,"scenarios":[{"path":"smoke.testra.json"}]}""")]
    [InlineData("""{"version":1,"scenarios":[{"path":"smoke.testra.json","tags":[""]}]}""")]
    [InlineData("""{"version":1,"scenarios":[{"path":"/outside.testra.json"}]}""")]
    public void InvalidManifestFails(string json) => Assert.False(SuiteFile.Read(json).Succeeded);
}
