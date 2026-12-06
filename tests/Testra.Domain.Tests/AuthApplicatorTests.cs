using FluentAssertions;
using Testra.Domain.Enums;
using Testra.Domain.Services;
using Testra.Domain.ValueObjects;

namespace Testra.Domain.Tests;

public class AuthApplicatorTests
{
    private readonly AuthApplicator _sut = new();

    [Fact]
    public void Apply_Bearer_AddsAuthorizationHeader()
    {
        var headers = new List<KeyValuePairItem>();
        var query = new List<KeyValuePairItem>();

        _sut.Apply(new RequestAuth { Type = AuthType.Bearer, BearerToken = "abc" }, headers, query);

        headers.Should().ContainSingle(h => h.Key == "Authorization" && h.Value == "Bearer abc");
    }

    [Fact]
    public void Apply_Basic_AddsBase64Authorization()
    {
        var headers = new List<KeyValuePairItem>();
        var query = new List<KeyValuePairItem>();

        _sut.Apply(new RequestAuth
        {
            Type = AuthType.Basic,
            BasicUsername = "user",
            BasicPassword = "pass"
        }, headers, query);

        headers.Should().ContainSingle(h => h.Key == "Authorization" && h.Value == "Basic dXNlcjpwYXNz");
    }

    [Fact]
    public void Apply_ApiKeyQuery_AddsQueryParam()
    {
        var headers = new List<KeyValuePairItem>();
        var query = new List<KeyValuePairItem>();

        _sut.Apply(new RequestAuth
        {
            Type = AuthType.ApiKey,
            ApiKeyName = "api_key",
            ApiKeyValue = "secret",
            ApiKeyLocation = ApiKeyLocation.Query
        }, headers, query);

        query.Should().ContainSingle(q => q.Key == "api_key" && q.Value == "secret");
        headers.Should().BeEmpty();
    }
}
