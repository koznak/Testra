using Testra.Application.Features.Requests;

namespace Testra.Application.Tests;

public sealed class ScenarioExecutionPolicyTests
{
    [Theory]
    [InlineData("https://staging.example.com:8080/path", true)]
    [InlineData("https://staging.example.com.evil.example", false)]
    [InlineData("https://user@staging.example.com", false)]
    [InlineData("file://staging.example.com/file", false)]
    public void ChecksResolvedHttpDestination(string url, bool allowed) =>
        Assert.Equal(allowed, new ScenarioExecutionPolicy("staging.example.com").Allows(url));
}
