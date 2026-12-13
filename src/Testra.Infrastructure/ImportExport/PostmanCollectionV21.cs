using System.Text.Json;
using Testra.Application.Abstractions.Security;
using Testra.Application.Features.Scenarios;
using System.Text.Json.Serialization;
using Testra.Application.Abstractions.ImportExport;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Domain.Services;
using Testra.Domain.ValueObjects;

namespace Testra.Infrastructure.ImportExport;

public sealed class PostmanCollectionImporter(ISecretProtector? secrets = null) : ICollectionImporter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public Task<Collection> ImportPostmanV21Async(string json, Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var model = JsonSerializer.Deserialize<PostmanCollectionDocument>(json, Options)
            ?? throw new InvalidOperationException("Unable to parse Postman collection JSON.");

        if (model.Info is null || string.IsNullOrWhiteSpace(model.Info.Name))
        {
            throw new InvalidOperationException("Postman collection is missing info.name.");
        }

        var collection = new Collection
        {
            WorkspaceId = workspaceId,
            Name = model.Info.Name.Trim(),
            Description = model.Info.Description ?? string.Empty
        };

        var folders = new List<Folder>();
        var requests = new List<ApiRequest>();
        ImportItems(model.Item, collection.Id, null, folders, requests, model.Auth, model.Event ?? []);
        collection.Variables = ReadVariables(model.Variable);
        foreach (var variable in collection.Variables) variable.CollectionId = collection.Id;

        collection.Folders = folders;
        collection.Requests = requests;
        return Task.FromResult(collection);
    }

    internal static List<Variable> ReadVariables(JsonElement entries)
    {
        var result = new Dictionary<string, Variable>(StringComparer.OrdinalIgnoreCase);
        if (entries.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return [];
        foreach (var entry in entries.EnumerateArray())
        {
            var key = entry.GetProperty("key").GetString();
            if (string.IsNullOrWhiteSpace(key)) continue;
            result[key] = new Variable
            {
                Key = key,
                Value = entry.TryGetProperty("value", out var value) ? value.ToString() : "",
                IsEnabled = !(entry.TryGetProperty("disabled", out var disabled) && disabled.ValueKind == JsonValueKind.True)
                    && !(entry.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False),
                IsSecret = entry.TryGetProperty("type", out var type) && type.ToString() == "secret"
            };
        }
        return result.Values.ToList();
    }

    private void ImportItems(
        List<PostmanItem>? items,
        Guid collectionId,
        Guid? parentFolderId,
        List<Folder> folders,
        List<ApiRequest> requests, PostmanAuth? inherited, List<JsonElement> events)
    {
        if (items is null)
        {
            return;
        }

        var order = 0;
        foreach (var item in items)
        {
            List<JsonElement> effective = item.Event is null ? events : [..events, ..item.Event];
            if (item.Request is not null)
            {
                item.Request.Auth ??= item.Auth ?? inherited;
                var request = MapRequest(item, collectionId, parentFolderId, order++);
                var tests = PostmanScripts.Convert(effective);
                if (item.Request.Auth?.Type is not (null or "noauth" or "basic" or "bearer" or "apikey"))
                    tests.Warnings.Add("Unsupported authentication");
                if (item.Request.Body?.Mode is not (null or "raw" or "urlencoded"))
                    tests.Warnings.Add("Unsupported body mode");
                if (tests.HasContent)
                    request.Body.ProtectedPostmanTests = (secrets ?? throw new InvalidOperationException("Local protection required."))
                        .Protect(JsonSerializer.Serialize(tests));
                requests.Add(request);
                continue;
            }

            var folder = new Folder
            {
                CollectionId = collectionId,
                ParentFolderId = parentFolderId,
                Name = string.IsNullOrWhiteSpace(item.Name) ? "Folder" : item.Name.Trim(),
                SortOrder = order++
            };
            folders.Add(folder);
            ImportItems(item.Item, collectionId, folder.Id, folders, requests, item.Auth ?? inherited, effective);
        }
    }

    private static ApiRequest MapRequest(PostmanItem item, Guid collectionId, Guid? folderId, int sortOrder)
    {
        var req = item.Request!;
        var url = req.Url?.Raw
                  ?? (req.Url?.Host is { Count: > 0 }
                      ? $"{req.Url.Protocol ?? "https"}://{string.Join('.', req.Url.Host)}/{string.Join('/', req.Url.Path ?? [])}"
                      : string.Empty);

        var query = (req.Url?.Query ?? [])
            .Select(q => new KeyValuePairItem
            {
                Key = q.Key ?? string.Empty,
                Value = q.Value ?? string.Empty,
                Description = q.Description ?? string.Empty,
                Enabled = q.Disabled != true
            }).ToList();

        if (query.Count > 0) url = url.Split('?')[0];
        if (req.Method != null && !Enum.GetNames<HttpMethodType>().Contains(req.Method, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Unsupported request method. Review the collection before importing.");

        var headers = (req.Header ?? [])
            .Select(h => new KeyValuePairItem
            {
                Key = h.Key ?? string.Empty,
                Value = h.Value ?? string.Empty,
                Description = h.Description ?? string.Empty,
                Enabled = h.Disabled != true
            }).ToList();

        var body = new RequestBody();
        if (req.Body is not null)
        {
            switch (req.Body.Mode)
            {
                case "raw":
                    body.Mode = GuessBodyMode(req.Body.Options?.Raw?.Language);
                    body.RawContent = req.Body.Raw ?? string.Empty;
                    body.ContentType = body.Mode switch
                    {
                        BodyMode.Json => "application/json",
                        BodyMode.Xml => "application/xml",
                        _ => "text/plain"
                    };
                    break;
                case "urlencoded":
                    body.Mode = BodyMode.FormUrlEncoded;
                    body.FormUrlEncoded = (req.Body.Urlencoded ?? [])
                        .Select(u => new KeyValuePairItem
                        {
                            Key = u.Key ?? string.Empty,
                            Value = u.Value ?? string.Empty,
                            Enabled = u.Disabled != true
                        }).ToList();
                    break;
                default:
                    body.Mode = BodyMode.None;
                    break;
            }
        }

        return new ApiRequest
        {
            CollectionId = collectionId,
            FolderId = folderId,
            Name = string.IsNullOrWhiteSpace(item.Name) ? "Request" : item.Name.Trim(),
            Method = ParseMethod(req.Method),
            Url = url,
            QueryParams = query,
            Headers = headers,
            Body = body,
            Auth = MapAuth(req.Auth),
            SortOrder = sortOrder
        };
    }

    private static RequestAuth MapAuth(PostmanAuth? auth)
    {
        if (auth is null || string.IsNullOrWhiteSpace(auth.Type) || auth.Type == "noauth")
        {
            return new RequestAuth();
        }

        return auth.Type.ToLowerInvariant() switch
        {
            "bearer" => new RequestAuth
            {
                Type = AuthType.Bearer,
                BearerToken = FindAuthValue(auth, "token")
            },
            "basic" => new RequestAuth
            {
                Type = AuthType.Basic,
                BasicUsername = FindAuthValue(auth, "username"),
                BasicPassword = FindAuthValue(auth, "password")
            },
            "apikey" => new RequestAuth
            {
                Type = AuthType.ApiKey,
                ApiKeyName = FindAuthValue(auth, "key"),
                ApiKeyValue = FindAuthValue(auth, "value"),
                ApiKeyLocation = string.Equals(FindAuthValue(auth, "in"), "query", StringComparison.OrdinalIgnoreCase)
                    ? ApiKeyLocation.Query
                    : ApiKeyLocation.Header
            },
            _ => new RequestAuth()
        };
    }

    private static string FindAuthValue(PostmanAuth auth, string key)
    {
        var bag = auth.Type.ToLowerInvariant() switch
        {
            "bearer" => auth.Bearer,
            "basic" => auth.Basic,
            "apikey" => auth.Apikey,
            _ => null
        };

        return bag?.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase))?.Value
               ?? string.Empty;
    }

    private static BodyMode GuessBodyMode(string? language) => language?.ToLowerInvariant() switch
    {
        "json" => BodyMode.Json,
        "xml" => BodyMode.Xml,
        _ => BodyMode.Raw
    };

    private static HttpMethodType ParseMethod(string? method) => method?.ToUpperInvariant() switch
    {
        "POST" => HttpMethodType.Post,
        "PUT" => HttpMethodType.Put,
        "PATCH" => HttpMethodType.Patch,
        "DELETE" => HttpMethodType.Delete,
        "HEAD" => HttpMethodType.Head,
        "OPTIONS" => HttpMethodType.Options,
        _ => HttpMethodType.Get
    };
}

public sealed class PostmanCollectionExporter : ICollectionExporter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public Task<string> ExportPostmanV21Async(Collection collection, CancellationToken cancellationToken = default)
    {
        var rootItems = new List<PostmanItem>();
        var foldersByParent = collection.Folders
            .GroupBy(f => f.ParentFolderId)
            .ToDictionary(g => g.Key ?? Guid.Empty, g => g.OrderBy(x => x.SortOrder).ToList());
        var requestsByFolder = collection.Requests
            .GroupBy(r => r.FolderId)
            .ToDictionary(g => g.Key ?? Guid.Empty, g => g.OrderBy(x => x.SortOrder).ToList());

        rootItems.AddRange(BuildItems(null, foldersByParent, requestsByFolder));

        var document = new PostmanCollectionDocument
        {
            Info = new PostmanInfo
            {
                Name = collection.Name,
                Description = collection.Description,
                Schema = "https://schema.getpostman.com/json/collection/v2.1.0/collection.json"
            },
            Item = rootItems
        };

        return Task.FromResult(JsonSerializer.Serialize(document, Options));
    }

    private static List<PostmanItem> BuildItems(
        Guid? parentFolderId,
        IReadOnlyDictionary<Guid, List<Folder>> foldersByParent,
        IReadOnlyDictionary<Guid, List<ApiRequest>> requestsByFolder)
    {
        var key = parentFolderId ?? Guid.Empty;
        var items = new List<PostmanItem>();

        if (foldersByParent.TryGetValue(key, out var folders))
        {
            foreach (var folder in folders)
            {
                items.Add(new PostmanItem
                {
                    Name = folder.Name,
                    Item = BuildItems(folder.Id, foldersByParent, requestsByFolder)
                });
            }
        }

        if (requestsByFolder.TryGetValue(key, out var requests))
        {
            foreach (var request in requests)
            {
                items.Add(MapRequestItem(request));
            }
        }

        return items;
    }

    private static PostmanItem MapRequestItem(ApiRequest request)
    {
        var headers = request.Headers.Select(h => new PostmanHeader
        {
            Key = h.Key,
            Value = h.Value,
            Description = h.Description,
            Disabled = !h.Enabled
        }).ToList();

        var query = request.QueryParams.Select(q => new PostmanQuery
        {
            Key = q.Key,
            Value = q.Value,
            Description = q.Description,
            Disabled = !q.Enabled
        }).ToList();

        PostmanBody? body = null;
        if (request.Body.Mode != BodyMode.None)
        {
            body = request.Body.Mode == BodyMode.FormUrlEncoded
                ? new PostmanBody
                {
                    Mode = "urlencoded",
                    Urlencoded = request.Body.FormUrlEncoded.Select(f => new PostmanUrlEncoded
                    {
                        Key = f.Key,
                        Value = f.Value,
                        Disabled = !f.Enabled
                    }).ToList()
                }
                : new PostmanBody
                {
                    Mode = "raw",
                    Raw = request.Body.RawContent,
                    Options = new PostmanBodyOptions
                    {
                        Raw = new PostmanRawOptions
                        {
                            Language = request.Body.Mode switch
                            {
                                BodyMode.Json => "json",
                                BodyMode.Xml => "xml",
                                _ => "text"
                            }
                        }
                    }
                };
        }

        return new PostmanItem
        {
            Name = request.Name,
            Request = new PostmanRequest
            {
                Method = request.Method.ToString().ToUpperInvariant(),
                Header = headers,
                Body = body,
                Auth = MapAuth(request.Auth),
                Url = new PostmanUrl
                {
                    Raw = request.Url,
                    Query = query
                }
            }
        };
    }

    private static string ExportCredential(string? value) =>
        value is not null && VariableResolver.IsReference(value) ? value : string.Empty;

    private static PostmanAuth? MapAuth(RequestAuth auth) => auth.Type switch
    {
        AuthType.Bearer => new PostmanAuth
        {
            Type = "bearer",
            Bearer = [new PostmanAuthValue { Key = "token", Value = ExportCredential(auth.BearerToken), Type = "string" }]
        },
        AuthType.Basic => new PostmanAuth
        {
            Type = "basic",
            Basic =
            [
                new PostmanAuthValue { Key = "username", Value = ExportCredential(auth.BasicUsername), Type = "string" },
                new PostmanAuthValue { Key = "password", Value = ExportCredential(auth.BasicPassword), Type = "string" }
            ]
        },
        AuthType.ApiKey => new PostmanAuth
        {
            Type = "apikey",
            Apikey =
            [
                new PostmanAuthValue { Key = "key", Value = auth.ApiKeyName, Type = "string" },
                new PostmanAuthValue { Key = "value", Value = ExportCredential(auth.ApiKeyValue), Type = "string" },
                new PostmanAuthValue
                {
                    Key = "in",
                    Value = auth.ApiKeyLocation == ApiKeyLocation.Query ? "query" : "header",
                    Type = "string"
                }
            ]
        },
        _ => null
    };
}

#region Postman DTOs

internal sealed class PostmanCollectionDocument
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Variable { get; set; }
    public PostmanAuth? Auth { get; set; }
    public PostmanInfo? Info { get; set; }
    public List<JsonElement>? Event { get; set; }
    public List<PostmanItem>? Item { get; set; }
}

internal sealed class PostmanInfo
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Schema { get; set; }
}

internal sealed class PostmanItem
{
    public string? Name { get; set; }
    public PostmanAuth? Auth { get; set; }
    public PostmanRequest? Request { get; set; }
    public List<JsonElement>? Event { get; set; }
    public List<PostmanItem>? Item { get; set; }
}

internal sealed class PostmanRequest
{
    public string? Method { get; set; }
    public List<PostmanHeader>? Header { get; set; }
    public PostmanBody? Body { get; set; }
    [JsonConverter(typeof(PostmanUrlConverter))]
    public PostmanUrl? Url { get; set; }
    public PostmanAuth? Auth { get; set; }
}

internal sealed class PostmanHeader
{
    public string? Key { get; set; }
    public string? Value { get; set; }
    public string? Description { get; set; }
    public bool? Disabled { get; set; }
}

internal sealed class PostmanUrlConverter : JsonConverter<PostmanUrl>
{
    public override PostmanUrl? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? new PostmanUrl { Raw = reader.GetString() }
            : JsonSerializer.Deserialize<PostmanUrl>(ref reader, options);

    public override void Write(Utf8JsonWriter writer, PostmanUrl value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options);
}

internal sealed class PostmanUrl
{
    public string? Raw { get; set; }
    public string? Protocol { get; set; }
    public List<string>? Host { get; set; }
    public List<string>? Path { get; set; }
    public List<PostmanQuery>? Query { get; set; }
}

internal sealed class PostmanQuery
{
    public string? Key { get; set; }
    public string? Value { get; set; }
    public string? Description { get; set; }
    public bool? Disabled { get; set; }
}

internal sealed class PostmanBody
{
    public string? Mode { get; set; }
    public string? Raw { get; set; }
    public List<PostmanUrlEncoded>? Urlencoded { get; set; }
    public PostmanBodyOptions? Options { get; set; }
}

internal sealed class PostmanUrlEncoded
{
    public string? Key { get; set; }
    public string? Value { get; set; }
    public bool? Disabled { get; set; }
}

internal sealed class PostmanBodyOptions
{
    public PostmanRawOptions? Raw { get; set; }
}

internal sealed class PostmanRawOptions
{
    public string? Language { get; set; }
}

internal sealed class PostmanAuth
{
    public string Type { get; set; } = "noauth";
    public List<PostmanAuthValue>? Bearer { get; set; }
    public List<PostmanAuthValue>? Basic { get; set; }
    public List<PostmanAuthValue>? Apikey { get; set; }
}

internal sealed class PostmanAuthValue
{
    public string? Key { get; set; }
    public string? Value { get; set; }
    public string? Type { get; set; }
}

#endregion
