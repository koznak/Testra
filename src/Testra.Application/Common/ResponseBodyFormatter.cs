using System.Text.Json;

namespace Testra.Application.Common;

/// <summary>
/// Turns a raw response body into text safe to hand to a UI text control.
/// </summary>
/// <remarks>
/// Text controls lay out every character they are given, on the UI thread.
/// Binding a multi-megabyte body (even unwrapped) blocks the UI for seconds or
/// minutes and can allocate gigabytes of layout runs. This formatter keeps the
/// displayed text bounded and reports how much of the body is actually shown,
/// while the caller retains the full body for copying.
/// </remarks>
public static class ResponseBodyFormatter
{
    /// <summary>
    /// Below this length the body is pretty-printed and rendered with wrapping.
    /// Larger bodies are rendered unwrapped, because wrapping a long run forces
    /// expensive line-break work during layout.
    /// </summary>
    public const int DefaultInlineLimit = 10_000;

    /// <summary>
    /// Maximum number of characters ever bound to a text control. This bounds the
    /// one-off cost of the first render as well as steady-state layout.
    /// </summary>
    public const int DefaultPreviewLimit = 25_000;

    private static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true };

    public static ResponseBodyPreview Format(
        string? body,
        int inlineLimit = DefaultInlineLimit,
        int previewLimit = DefaultPreviewLimit)
    {
        if (string.IsNullOrEmpty(body))
        {
            return new ResponseBodyPreview(string.Empty, string.Empty, false);
        }

        var length = body.Length;

        // Bounded preview: the caller keeps the full body for copying.
        if (length > previewLimit)
        {
            return new ResponseBodyPreview(
                body[..previewLimit],
                $"Preview limited to the first {previewLimit:N0} of {length:N0} characters — use Copy for the full response.",
                true);
        }

        // Large but displayable: show as-is, unwrapped. Re-indenting would inflate
        // the text handed to layout, and wrapping causes extra line-break passes.
        if (length > inlineLimit)
        {
            return new ResponseBodyPreview(
                body,
                $"Large response ({length:N0} characters) shown unwrapped — use Copy for the full body.",
                true);
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return new ResponseBodyPreview(JsonSerializer.Serialize(doc, IndentedOptions), string.Empty, false);
        }
        catch (JsonException)
        {
            // Not valid JSON: show it verbatim.
            return new ResponseBodyPreview(body, string.Empty, false);
        }
    }
}

/// <param name="Text">Bounded text that is safe to bind to a text control.</param>
/// <param name="Note">Non-empty when the preview does not cover the whole body.</param>
/// <param name="IsPartial">True when the displayed text omits part of the body.</param>
public sealed record ResponseBodyPreview(string Text, string Note, bool IsPartial);
