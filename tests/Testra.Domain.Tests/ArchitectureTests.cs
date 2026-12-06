using FluentAssertions;
using NetArchTest.Rules;

namespace Testra.Domain.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Domain_Should_Not_Reference_Application_Or_Infrastructure_Or_WinUI()
    {
        var result = Types.InAssembly(typeof(Testra.Domain.Entities.Workspace).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Testra.Application",
                "Testra.Infrastructure",
                "Testra.App.WinUI")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }
}
