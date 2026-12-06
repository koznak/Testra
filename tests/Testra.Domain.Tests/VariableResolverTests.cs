using FluentAssertions;
using Testra.Domain.Entities;
using Testra.Domain.Services;

namespace Testra.Domain.Tests;

public class VariableResolverTests
{
    private readonly VariableResolver _sut = new();

    [Fact]
    public void Resolve_ReplacesEnvironmentVariables()
    {
        var context = _sut.BuildContext(
            environmentVariables: [new Variable { Key = "baseUrl", Value = "https://api.test", IsEnabled = true }]);

        var result = _sut.Resolve("{{baseUrl}}/users", context);

        result.Should().Be("https://api.test/users");
    }

    [Fact]
    public void Resolve_PrefersEnvironmentOverCollectionAndGlobals()
    {
        var context = _sut.BuildContext(
            environmentVariables: [new Variable { Key = "token", Value = "env", IsEnabled = true }],
            collectionVariables: [new Variable { Key = "token", Value = "collection", IsEnabled = true }],
            globalVariables: [new Variable { Key = "token", Value = "global", IsEnabled = true }]);

        _sut.Resolve("{{token}}", context).Should().Be("env");
    }

    [Fact]
    public void Resolve_LeavesUnknownVariablesIntact()
    {
        var context = _sut.BuildContext();
        _sut.Resolve("Hello {{missing}}", context).Should().Be("Hello {{missing}}");
    }

    [Fact]
    public void Resolve_IgnoresDisabledVariables()
    {
        var context = _sut.BuildContext(
            environmentVariables: [new Variable { Key = "x", Value = "1", IsEnabled = false }]);

        _sut.Resolve("{{x}}", context).Should().Be("{{x}}");
    }
}
