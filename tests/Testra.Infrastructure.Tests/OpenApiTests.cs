using Testra.Infrastructure.ImportExport;

namespace Testra.Infrastructure.Tests;

public sealed class OpenApiTests
{
    [Fact]
    public void YamlImportResolvesLocalSchemaAndChecksACompleteResponse()
    {
        var document = new OpenApiImporter().Read("""
            openapi: 3.0.3
            info:
              title: Pet service
            servers:
              - url: https://api.example
            paths:
              /pets/{id}:
                get:
                  tags: [Pets]
                  responses:
                    '200':
                      content:
                        application/json:
                          schema:
                            $ref: '#/components/schemas/Pet'
            components:
              schemas:
                Pet:
                  type: object
                  required: [id]
                  properties:
                    id:
                      type: integer
            """);
        var operation = Assert.Single(document.Operations);
        Assert.Equal("Pets", operation.Tag);
        Assert.Equal("{{baseUrl}}/pets/{{id}}", operation.Request.Url);
        var contracts = operation.Request.Body.ResponseContracts;
        var validator = new ResponseContractValidator();
        Assert.True(validator.Validate(contracts, 200, "application/json; charset=utf-8", """{"id":1}""", false).Passed);
        Assert.False(validator.Validate(contracts, 200, "application/json", "{}", false).Passed);
        Assert.False(validator.Validate(contracts, 200, "application/json", """{"id":1}""", true).Passed);
        Assert.False(validator.Validate(contracts, 201, "application/json", """{"id":1}""", false).Passed);
    }

    [Fact]
    public void ExternalReferencesAreRejected()
    {
        Assert.Throws<FormatException>(() => new OpenApiImporter().Read("""
            {"openapi":"3.1.0","paths":{"$ref":"https://example.test/remote.json"}}
            """));
    }
}
