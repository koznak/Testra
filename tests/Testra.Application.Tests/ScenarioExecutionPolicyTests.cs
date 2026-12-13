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

    [Theory]
    [InlineData("https://staging.example.com:8080/path", true)]
    [InlineData("https://staging.example.com.evil.example", false)]
    [InlineData("https://user@staging.example.com", false)]
    [InlineData("file://staging.example.com/file", false)]
    public void ChecksResolvedHttpDestination(string url, bool allowed) =>
        Assert.Equal(allowed, new ScenarioExecutionPolicy("staging.example.com").Allows(url));
}
