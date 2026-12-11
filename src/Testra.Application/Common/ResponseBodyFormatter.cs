using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Testra.Application.Common;

/// <summary>Builds a bounded response preview for desktop text layout.</summary>
public static class ResponseBodyFormatter
{
    public const int DefaultPreviewLimit = 25_000;

    public static ResponseBodyPreview Format(string? body, int previewLimit = DefaultPreviewLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(previewLimit);
        if (string.IsNullOrEmpty(body))
        {
            return new(string.Empty, string.Empty, false);
        }

        var raw = Bound(body, previewLimit);
        var partial = raw.Length < body.Length;
        var start = raw.AsSpan().TrimStart();
        if (start.IsEmpty || start[0] is not ('{' or '['))
        {
            return Preview(raw, partial, previewLimit);
        }

        try
        {
            // Parse only the displayable prefix and stop writing once indentation reaches the budget.
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(raw), isFinalBlock: !partial, state: default);
            var output = new ArrayBufferWriter<byte>();
            using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });

            while (reader.Read())
            {
                CopyToken(ref reader, writer);
                if (writer.BytesPending + writer.BytesCommitted > previewLimit)
                {
                    writer.Flush();
                    return Preview(Bound(Encoding.UTF8.GetString(output.WrittenSpan), previewLimit),
                        partial: true, previewLimit);
                }
            }

            writer.Flush();
            return Preview(Encoding.UTF8.GetString(output.WrittenSpan), partial, previewLimit);
        }
        catch (JsonException)
        {
            return Preview(raw, partial, previewLimit);
        }
    }

    public static string Bound(string text, int limit = DefaultPreviewLimit)
    {
        if (text.Length <= limit)
        {
            return text;
        }

        // Avoid cutting a UTF-16 surrogate pair at the preview edge.
        return text[..(limit > 0 && char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit)];
    }

    private static ResponseBodyPreview Preview(string text, bool partial, int limit) =>
        new(text, partial ? $"Preview limited to {limit:N0} characters — use Copy for the full response." : string.Empty, partial);

    private static void CopyToken(ref Utf8JsonReader reader, Utf8JsonWriter writer)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject: writer.WriteStartObject(); break;
            case JsonTokenType.EndObject: writer.WriteEndObject(); break;
            case JsonTokenType.StartArray: writer.WriteStartArray(); break;
            case JsonTokenType.EndArray: writer.WriteEndArray(); break;
            case JsonTokenType.PropertyName: writer.WritePropertyName(reader.GetString()!); break;
            case JsonTokenType.String: writer.WriteStringValue(reader.GetString()); break;
            case JsonTokenType.True: writer.WriteBooleanValue(true); break;
            case JsonTokenType.False: writer.WriteBooleanValue(false); break;
            case JsonTokenType.Null: writer.WriteNullValue(); break;
            case JsonTokenType.Number:
                using (var number = JsonDocument.ParseValue(ref reader))
                {
                    number.RootElement.WriteTo(writer);
                }
                break;
        }
    }
}

public sealed record ResponseBodyPreview(string Text, string Note, bool IsPartial);
