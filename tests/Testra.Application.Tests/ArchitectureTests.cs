using FluentAssertions;
using NetArchTest.Rules;
using Testra.Application.Common;

namespace Testra.Application.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Application_Should_Not_Reference_Infrastructure_Or_Ui()
    {
        var result = Types.InAssembly(typeof(Result).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("Testra.Infrastructure", "Testra.App.Avalonia", "Testra.App.WinUI")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }
}
