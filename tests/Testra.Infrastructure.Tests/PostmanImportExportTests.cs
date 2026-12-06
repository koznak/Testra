using FluentAssertions;
using Testra.Domain.Enums;
using Testra.Infrastructure.ImportExport;

namespace Testra.Infrastructure.Tests;

public class PostmanImportExportTests
{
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
