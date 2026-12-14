using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class FailureReviewTests
{
    private static readonly ScenarioStep First = new("Create", HttpMethodType.Post, "https://example.test",
        [], [], "original", [new("status", "201", null, null)], [new("$.id", "itemId")]);

    [Fact]
    public void Retry_is_a_separate_prefix_with_all_checks_and_approvals()
    {
        var plan = new ScenarioPlan([First, First, First]);
        var retry = FailureReview.Retry(plan, 1, "corrected");
        Assert.Equal(2, retry.Steps.Count);
        Assert.All(retry.Steps, step => Assert.True(step.RequiresApproval));
        Assert.Equal("original", retry.Steps[0].Body);
        Assert.Equal("corrected", retry.Steps[1].Body);
        Assert.Equal("original", plan.Steps[1].Body);
        Assert.Equal(First.Assertions, retry.Steps[1].Assertions);
    }

    [Fact]
    public void Shared_failure_summary_omits_values_and_identifies_capture_source()
    {
        var text = FailureReview.Describe([First, First with { Body = "{{itemId}} / {{region}}" }], 1, "400",
            [new("JSON private", false, "private", "private")], false);
        Assert.Contains("capture declared in step 1", text);
        Assert.Contains("environment or unresolved", text);
        Assert.DoesNotContain("private", text);
    }
}
