using System.Text;
using System.Text.Json;
using Testra.Application.Abstractions.Llm;

namespace Testra.Infrastructure.Llm;

internal static class ChatStream
{
    public static void CheckFinish(JsonElement choice)
    {
        if (choice.TryGetProperty("finish_reason", out var reason) && reason.GetString() is not (null or "stop"))
            throw new JsonException();
    }

    public static (int? Input, int? Output) Usage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return default;
        int? Count(string name) => usage.TryGetProperty(name, out var count) && count.ValueKind == JsonValueKind.Number
            && count.TryGetInt32(out var n) && n >= 0 ? n : null;
        return (Count("prompt_tokens"), Count("completion_tokens"));
    }

    public static async Task<AiCompletion> ReadAsync(Stream stream, IProgress<AiDelta>? progress, CancellationToken token)
    {
        var result = new StringBuilder();
        var buffer = new byte[8192];
        using var line = new MemoryStream();
        var budget = 4 * 1024 * 1024;
        (int? Input, int? Output) usage = default;
        while (await stream.ReadAsync(buffer, token).ConfigureAwait(false) is var count && count > 0)
        {
            token.ThrowIfCancellationRequested();
            budget -= count;
            if (budget < 0) throw new JsonException();
            for (var i = 0; i < count; i++)
            {
                if (buffer[i] != '\n')
                {
                    if (line.Length >= 1024 * 1024) throw new JsonException();
                    line.WriteByte(buffer[i]);
                    continue;
                }
                var data = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
                line.SetLength(0);
                if (!data.StartsWith("data:", StringComparison.Ordinal)) continue;
                data = data[5..].Trim();
                if (data == "[DONE]")
                {
                    if (result.Length == 0) throw new JsonException();
                    return new(result.ToString(), usage.Input, usage.Output);
                }
                using var doc = JsonDocument.Parse(data);
                var root = doc.RootElement;
                if (root.TryGetProperty("error", out _)) throw new JsonException();
                if (root.TryGetProperty("usage", out _)) usage = Usage(root);
                var choices = root.GetProperty("choices");
                if (choices.GetArrayLength() == 0) continue;
                var choice = choices[0];
                CheckFinish(choice);
                if (choice.GetProperty("delta").TryGetProperty("content", out var content)
                    && content.GetString() is { Length: > 0 } text)
                {
                    if (result.Length + text.Length > 256 * 1024) throw new JsonException();
                    result.Append(text);
                    progress?.Report(new AiDelta(text));
                }
            }
        }
        throw new JsonException();
    }
}
