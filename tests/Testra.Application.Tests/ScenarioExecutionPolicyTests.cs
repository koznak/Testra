using Testra.Application.Features.Requests;

namespace Testra.Application.Tests;

public sealed class ScenarioExecutionPolicyTests
{
    [Fact]
    public void Generated_steps_require_fresh_confirmation_without_losing_the_host_policy()
    {
        var regular = new ScenarioExecutionPolicy("dev.test");
        var guarded = regular.WithMandatoryApproval();
        Assert.True(guarded.RequiresConfirmation("dev.test"));
        Assert.False(regular.RequiresConfirmation("dev.test"));
        Assert.False(guarded.Allows("https://other.test"));
        Assert.True(new ScenarioExecutionPolicy(null).WithMandatoryApproval().ControlsRedirects);
    }

    [Fact]
    public void Model_access_can_be_limited_to_exact_origins()
    {
        var policy = new Testra.Application.Abstractions.Llm.ModelEndpointPolicy("http://localhost:11434,https://models.test");
        Assert.True(policy.Allows("http://localhost:11434/v1"));
        Assert.True(policy.Allows("https://models.test/v1/chat/completions"));
        Assert.False(policy.Allows("https://models.test:123/v1"));
        Assert.False(policy.Allows("http://models.test/v1"));
        Assert.False(policy.Allows("https://user@models.test/v1"));
        Assert.False(policy.Allows("https://models.test/v1?key=value"));
        Assert.False(new Testra.Application.Abstractions.Llm.ModelEndpointPolicy("").Allows("https://models.test"));
    }

    [Theory]
    [InlineData("https://staging.example.com:8080/path", true)]
    [InlineData("https://staging.example.com.evil.example", false)]
    [InlineData("https://user@staging.example.com", false)]
    [InlineData("file://staging.example.com/file", false)]
    public void ChecksResolvedHttpDestination(string url, bool allowed) =>
        Assert.Equal(allowed, new ScenarioExecutionPolicy("staging.example.com").Allows(url));
}
