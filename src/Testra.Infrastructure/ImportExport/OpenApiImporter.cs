using System.Text.Json;
using System.Text.Json.Nodes;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Testra.Infrastructure.ImportExport;

public sealed class OpenApiImporter : IOpenApiImporter
{
    public OpenApiImport Read(string source)
    {
        if (source.Length > 5_000_000)
            throw new FormatException("The OpenAPI document exceeds the 5 MB import limit.");

        JsonObject document;
        try
        {
            if (source.TrimStart().StartsWith('{'))
            {
                document = JsonNode.Parse(source)?.AsObject() ?? throw new FormatException("Empty OpenAPI document.");
            }
            else
            {
                var yaml = new YamlStream();
                yaml.Load(new StringReader(source));
                var budget = 100_000;
                document = ConvertYaml(yaml.Documents.Single().RootNode, ref budget, 0)?.AsObject()
                    ?? throw new FormatException("Empty OpenAPI document.");
            }
        }
        catch (Exception ex) when (ex is JsonException or YamlException or InvalidOperationException)
        {
            throw new FormatException("The OpenAPI document must be a single JSON or YAML object.", ex);
        }

        var version = Text(document["openapi"]);
        if (version is null || !(version.StartsWith("3.0.", StringComparison.Ordinal) ||
            version.StartsWith("3.1.", StringComparison.Ordinal)))
            throw new FormatException("Use an OpenAPI 3.0 or 3.1 document.");

        var budgetRefs = 100_000;
        var expanded = Expand(document, document, new HashSet<string>(), version.StartsWith("3.0.", StringComparison.Ordinal),
            ref budgetRefs, 0)!.AsObject();
        var operations = new List<OpenApiOperation>();
        var server = FirstServer(expanded) ?? string.Empty;
        foreach (var path in expanded["paths"]?.AsObject() ?? new JsonObject())
        {
            if (!path.Key.StartsWith('/') || path.Value is not JsonObject pathItem)
                continue;
            foreach (var operation in pathItem)
            {
                if (!ScenarioPlanParser.TryParseMethod(operation.Key, out var method) || operation.Value is not JsonObject spec)
                    continue;
                var url = (FirstServer(spec) ?? FirstServer(pathItem)) is { } specific
                    ? specific.TrimEnd('/') : "{{baseUrl}}";
                var request = new ApiRequest
                {
                    Name = Text(spec["summary"]) ?? Text(spec["operationId"]) ?? $"{operation.Key.ToUpperInvariant()} {path.Key}",
                    Method = method,
                    Url = url + System.Text.RegularExpressions.Regex.Replace(path.Key, @"\{([^{}]+)\}", "{{$1}}")
                };
                var parameters = Items(pathItem["parameters"]).Concat(Items(spec["parameters"]))
                    .OfType<JsonObject>().GroupBy(p => (Text(p["in"]), Text(p["name"]))).Select(g => g.Last());
                foreach (var parameter in parameters)
                {
                    if (Text(parameter["name"]) is not { Length: > 0 } key)
                        continue;
                    var example = parameter["example"] ?? parameter["schema"]?["example"] ?? parameter["schema"]?["default"];
                    var row = new KeyValuePairItem
                    {
                        Key = key, Value = Text(example) ?? example?.ToJsonString() ?? $"{{{{{key}}}}}", Enabled = true
                    };
                    switch (Text(parameter["in"]))
                    {
                        case "query": request.QueryParams.Add(row); break;
                        case "header": request.Headers.Add(row); break;
                    }
                }

                if (spec["requestBody"]?["content"] is JsonObject bodyContent)
                {
                    var entry = bodyContent.FirstOrDefault(pair => IsJson(pair.Key));
                    var example = entry.Value?["example"] ?? entry.Value?["schema"]?["example"]
                        ?? (entry.Value?["examples"] as JsonObject)?.FirstOrDefault().Value?["value"];
                    if (example is not null)
                    {
                        request.Body.Mode = BodyMode.Json;
                        request.Body.ContentType = entry.Key;
                        request.Body.RawContent = example.ToJsonString();
                    }
                }

                foreach (var response in spec["responses"] as JsonObject ?? new JsonObject())
                {
                    foreach (var media in response.Value?["content"] as JsonObject ?? new JsonObject())
                    {
                        if (IsJson(media.Key) && media.Value?["schema"] is { } schema)
                            request.Body.ResponseContracts.Add(new ResponseContract(response.Key, media.Key, schema.ToJsonString()));
                    }
                }

                var tag = Items(spec["tags"]).Select(Text).FirstOrDefault() ?? "Operations";
                operations.Add(new OpenApiOperation(tag, request));
            }
        }
        return new OpenApiImport(Text(expanded["info"]?["title"]) ?? "OpenAPI", server, operations);
    }

    internal static bool IsJson(string value) =>
        value.Equals("application/json", StringComparison.OrdinalIgnoreCase) || value.EndsWith("+json", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<JsonNode?> Items(JsonNode? node) => node as JsonArray ?? new JsonArray();
    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string? FirstServer(JsonObject node)
    {
        var server = Items(node["servers"]).FirstOrDefault();
        var url = Text(server?["url"]);
        if (url is not null && server?["variables"] is JsonObject variables)
        {
            foreach (var variable in variables)
                url = url.Replace("{" + variable.Key + "}", Text(variable.Value?["default"]) ?? "", StringComparison.Ordinal);
        }
        return Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "https" or "http" &&
            address.UserInfo.Length == 0 && address.Query.Length == 0 && address.Fragment.Length == 0 ? url : null;
    }

    private static JsonNode? Expand(JsonNode? node, JsonObject root, HashSet<string> active, bool legacy, ref int budget, int depth)
    {
        if (--budget < 0 || depth > 80)
            throw new FormatException("The OpenAPI reference tree is too large.");
        if (node is JsonObject obj)
        {
            if (Text(obj["$ref"]) is { } reference)
            {
                if (!reference.StartsWith("#/", StringComparison.Ordinal) || !active.Add(reference))
                    throw new FormatException("OpenAPI import supports local, non-recursive references.");
                JsonNode? target = root;
                foreach (var part in Uri.UnescapeDataString(reference[2..]).Split('/'))
                {
                    var key = part.Replace("~1", "/").Replace("~0", "~");
                    target = target switch
                    {
                        JsonObject map => map[key],
                        JsonArray array when int.TryParse(key, out var index) && index >= 0 && index < array.Count => array[index],
                        _ => null
                    };
                }
                if (target is null)
                    throw new FormatException($"Unresolved OpenAPI reference {reference}.");
                var result = Expand(target, root, active, legacy, ref budget, depth + 1);
                active.Remove(reference);
                return result;
            }

            var copy = new JsonObject();
            foreach (var pair in obj)
                copy[pair.Key] = Expand(pair.Value, root, active, legacy, ref budget, depth + 1);
            if (legacy && copy["nullable"]?.ToJsonString() == "true" && Text(copy["type"]) is { } type)
                copy["type"] = new JsonArray(JsonValue.Create(type), JsonValue.Create("null"));
            if (legacy && copy["minimum"] is { } min && copy["exclusiveMinimum"]?.ToJsonString() == "true")
                copy["exclusiveMinimum"] = min.DeepClone();
            else if (legacy && copy["exclusiveMinimum"]?.ToJsonString() == "false")
                copy.Remove("exclusiveMinimum");
            if (legacy && copy["maximum"] is { } max && copy["exclusiveMaximum"]?.ToJsonString() == "true")
                copy["exclusiveMaximum"] = max.DeepClone();
            else if (legacy && copy["exclusiveMaximum"]?.ToJsonString() == "false")
                copy.Remove("exclusiveMaximum");
            return copy;
        }
        if (node is JsonArray items)
        {
            var copy = new JsonArray();
            foreach (var item in items)
                copy.Add(Expand(item, root, active, legacy, ref budget, depth + 1));
            return copy;
        }
        return node?.DeepClone();
    }

    private static JsonNode? ConvertYaml(YamlNode node, ref int budget, int depth)
    {
        if (--budget < 0 || depth > 80)
            throw new FormatException("The OpenAPI YAML tree is too large.");
        switch (node)
        {
            case YamlMappingNode map:
                var obj = new JsonObject();
                foreach (var pair in map.Children)
                {
                    if (pair.Key is not YamlScalarNode { Value: { } key })
                        throw new FormatException("OpenAPI YAML requires string keys.");
                    obj.Add(key, ConvertYaml(pair.Value, ref budget, depth + 1));
                }
                return obj;
            case YamlSequenceNode seq:
                var array = new JsonArray();
                foreach (var item in seq.Children)
                    array.Add(ConvertYaml(item, ref budget, depth + 1));
                return array;
            case YamlScalarNode scalar:
                if (scalar.Style == ScalarStyle.Plain && scalar.Value is { } value)
                {
                    try
                    {
                        if (value.Length > 0 && (char.IsDigit(value[0]) || value[0] == '-' || value is "true" or "false" or "null"))
                            return JsonNode.Parse(value);
                    }
                    catch (JsonException) { }
                }
                return JsonValue.Create(scalar.Value);
            default:
                throw new FormatException("Unsupported YAML node.");
        }
    }
}
