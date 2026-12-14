using Testra.Application.Features.Requests;
using Testra.Domain.Enums;

namespace Testra.Application.Tests;

public class CurlImportTests
{
    [Fact]
    public void Preserves_quoted_body_and_header()
    {
        var request = CurlImport.Parse("""curl 'https://example.test' -H "X-Trace: a b" -d '{"id":2}'""");
        Assert.Equal(HttpMethodType.Post, request.Method);
        Assert.Equal("a b", Assert.Single(request.Headers).Value);
        Assert.Equal("""{"id":2}""", request.Body);
    }

    [Theory]
    [InlineData("curl https://example.test -d @file")]
    [InlineData("curl file:///local")]
    [InlineData("curl https://example.test ; command")]
    [InlineData("curl https://example.test -X")]
    [InlineData("curl 'unclosed")]
    public void Unsupported_forms_fail_before_creating_a_tab(string text) =>
        Assert.Throws<FormatException>(() => CurlImport.Parse(text));
}
