using Microsoft.EntityFrameworkCore;
using Testra.Infrastructure.Persistence;
using FluentAssertions;
using Testra.Domain.Enums;
using Testra.Infrastructure.ImportExport;

namespace Testra.Infrastructure.Tests;

public class PostmanImportExportTests
{
    private sealed class Protector : Testra.Application.Abstractions.Security.ISecretProtector
    {
        public string Protect(string plainText) => "protected-" + plainText;
        public string Unprotect(string protectedText) => protectedText[10..];
    }

    [Fact]
    public async Task Converts_complete_events_only_and_preserves_unsupported_source()
    {
        var secrets = new Protector();
        var result = await new PostmanCollectionImporter(secrets).ImportPostmanV21Async("""
            {"info":{"name":"Tests"},"event":[{"listen":"test","script":{"exec":["pm.test('ok', function () { pm.response.to.have.status(200); });"]}}],
            "item":[{"request":{"url":"https://example.org"},"event":[
              {"listen":"test","script":{"exec":"pm.expect(pm.response.json().data[0].id).to.equal(1); pm.environment.set('id', pm.response.json().id);"}},
              {"listen":"test","script":{"exec":"pm.response.to.have.status(404); custom();"}},
              {"listen":"prerequest","script":{"exec":"custom();"}}]}]}
            """, Guid.NewGuid());
        var tests = Testra.Application.Features.Scenarios.PostmanTests.Read(result.Requests.Single().Body.Clone(), secrets)!;
        tests.Assertions.Select(a => a.Expected).Should().Equal("200", "1");
        tests.Assertions.Last().Path.Should().Be("$.data[0].id");
        tests.Captures.Single().Name.Should().Be("id");
        tests.UnsupportedEvents.Should().HaveCount(2);
        tests.Summary.Should().NotContain("custom");
    }

    [Fact]
    public async Task Preview_is_atomic_and_resolves_scopes()
    {
        await using var db = new TestraDbContext(new DbContextOptionsBuilder<TestraDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var migration = new PostmanMigration(db, new PostmanCollectionImporter(), new Protector());
        string[] files = [
            """{"info":{"name":"Demo"},"variable":[{"key":"a","value":"1"}],"auth":{"type":"bearer","bearer":[{"key":"token","value":"private"}]},"item":[{"item":[{"request":{"url":"https://example.org"}},{"request":{"url":{"raw":"https://example.org?q=1","query":[{"key":"q","value":"1"}]},"auth":{"type":"noauth"}}}]}]}""",
            """{"_postman_variable_scope":"environment","name":"Dev","values":[{"key":"b","type":"secret","value":"private"}]}""",
            """{"_postman_variable_scope":"globals","values":[{"key":"c","enabled":false}]}"""
        ];
        var id = Guid.NewGuid();
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => migration.PreviewAsync(id, [..files, "{"]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => migration.CommitAsync());
        var report = await migration.PreviewAsync(id, files);
        report.Should().NotContain("private");
        (await db.Requests.CountAsync()).Should().Be(0);
        await migration.CommitAsync();
        db.ChangeTracker.Clear();
        var requests = await db.Requests.OrderBy(x => x.SortOrder).ToListAsync();
        requests[0].Auth.BearerToken.Should().EndWith("protected-private");
        requests[1].Auth.Type.Should().Be(AuthType.None);
        requests[1].Url.Should().Be("https://example.org");
        (await db.Variables.CountAsync()).Should().Be(3);
        (await db.Variables.SingleAsync(v => v.IsSecret)).Value.Should().Be("protected-private");
        (await migration.PreviewAsync(id, files)).Should().Contain("Demo (2)").And.Contain("1 existing");
    }

    [Fact]
    public async Task Import_Then_Export_RoundTripsCollectionNameAndRequest()
    {
        const string json = """
            {
              "info": {
                "name": "Demo",
                "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json"
              },
              "item": [
                {
                  "name": "Get Users",
                  "request": {
                    "method": "GET",
                    "header": [{ "key": "Accept", "value": "application/json" }],
                    "url": { "raw": "https://api.example.com/users", "query": [] }
                  }
                }
              ]
            }
            """;

        var importer = new PostmanCollectionImporter();
        var exporter = new PostmanCollectionExporter();
        var workspaceId = Guid.NewGuid();

        var collection = await importer.ImportPostmanV21Async(json, workspaceId);
        collection.Name.Should().Be("Demo");
        collection.Requests.Should().ContainSingle();
        collection.Requests[0].Method.Should().Be(HttpMethodType.Get);
        collection.Requests[0].Url.Should().Be("https://api.example.com/users");

        var exported = await exporter.ExportPostmanV21Async(collection);
        exported.Should().Contain("Demo");
        exported.Should().Contain("Get Users");
        exported.Should().Contain("https://api.example.com/users");
    }
}
