using System.Text.Json;

namespace Testra.App.Avalonia.ViewModels;

public sealed class JsonResponseNode(string name, JsonElement value)
{
    private const int ChildrenLimit = 200;
    private IReadOnlyList<JsonResponseNode>? _children;

    public string Label => value.ValueKind switch
    {
        JsonValueKind.Object => $"{name}  {{ }}",
        JsonValueKind.Array => $"{name}  [{value.GetArrayLength()}]",
        JsonValueKind.Undefined => name,
        _ => $"{name}  {value.GetRawText()}"
    };

    public IReadOnlyList<JsonResponseNode> Children => _children ??= BuildChildren();

    private IReadOnlyList<JsonResponseNode> BuildChildren()
    {
        var children = value.ValueKind switch
        {
            JsonValueKind.Object => value.EnumerateObject().Take(ChildrenLimit + 1)
                .Select(property => new JsonResponseNode(property.Name, property.Value)).ToList(),
            JsonValueKind.Array => value.EnumerateArray().Take(ChildrenLimit + 1)
                .Select((item, index) => new JsonResponseNode($"[{index}]", item)).ToList(),
            _ => []
        };

        if (children.Count > ChildrenLimit)
        {
            children[ChildrenLimit] = new JsonResponseNode("More items are available in the response text.", default);
        }

        return children;
    }

    public static IReadOnlyList<JsonResponseNode> Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.Length > 120_000)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return [new JsonResponseNode("Root", document.RootElement.Clone())];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
