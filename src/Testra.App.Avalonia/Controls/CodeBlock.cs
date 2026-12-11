using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Testra.App.Avalonia.Controls;

/// <summary>
/// A selectable, monospaced code block that colours JSON tokens.
/// <para>
/// A plain grey body is the single biggest thing that makes an API client look unfinished:
/// every serious client colours keys, strings, numbers and literals so structure is readable
/// at a glance. This keeps text selection and copy behaviour intact by emitting <see cref="Run"/>
/// inlines instead of drawing its own text.
/// </para>
/// <para>
/// Bodies above <see cref="HighlightLimit"/> characters are not tokenised: building hundreds
/// of thousands of inline runs would cost more than it helps, so those fall back to plain text.
/// </para>
/// </summary>
public class CodeBlock : SelectableTextBlock
{
    /// <summary>Above this size the body is rendered without tokenising.</summary>
    public const int HighlightLimit = 120_000;

    public static readonly StyledProperty<string?> CodeProperty =
        AvaloniaProperty.Register<CodeBlock, string?>(nameof(Code));

    public static readonly StyledProperty<bool> HighlightProperty =
        AvaloniaProperty.Register<CodeBlock, bool>(nameof(Highlight), true);

    public static readonly StyledProperty<IBrush?> KeyBrushProperty =
        AvaloniaProperty.Register<CodeBlock, IBrush?>(nameof(KeyBrush));

    public static readonly StyledProperty<IBrush?> StringBrushProperty =
        AvaloniaProperty.Register<CodeBlock, IBrush?>(nameof(StringBrush));

    public static readonly StyledProperty<IBrush?> NumberBrushProperty =
        AvaloniaProperty.Register<CodeBlock, IBrush?>(nameof(NumberBrush));

    public static readonly StyledProperty<IBrush?> LiteralBrushProperty =
        AvaloniaProperty.Register<CodeBlock, IBrush?>(nameof(LiteralBrush));

    public static readonly StyledProperty<IBrush?> PunctuationBrushProperty =
        AvaloniaProperty.Register<CodeBlock, IBrush?>(nameof(PunctuationBrush));

    static CodeBlock()
    {
        CodeProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
        HighlightProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
        KeyBrushProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
        StringBrushProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
        NumberBrushProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
        LiteralBrushProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
        PunctuationBrushProperty.Changed.AddClassHandler<CodeBlock>((b, _) => b.Rebuild());
    }

    public string? Code
    {
        get => GetValue(CodeProperty);
        set => SetValue(CodeProperty, value);
    }

    public bool Highlight
    {
        get => GetValue(HighlightProperty);
        set => SetValue(HighlightProperty, value);
    }

    public IBrush? KeyBrush
    {
        get => GetValue(KeyBrushProperty);
        set => SetValue(KeyBrushProperty, value);
    }

    public IBrush? StringBrush
    {
        get => GetValue(StringBrushProperty);
        set => SetValue(StringBrushProperty, value);
    }

    public IBrush? NumberBrush
    {
        get => GetValue(NumberBrushProperty);
        set => SetValue(NumberBrushProperty, value);
    }

    public IBrush? LiteralBrush
    {
        get => GetValue(LiteralBrushProperty);
        set => SetValue(LiteralBrushProperty, value);
    }

    public IBrush? PunctuationBrush
    {
        get => GetValue(PunctuationBrushProperty);
        set => SetValue(PunctuationBrushProperty, value);
    }

    private void Rebuild()
    {
        Inlines ??= new InlineCollection();
        Inlines.Clear();

        var code = Code;
        if (string.IsNullOrEmpty(code))
        {
            return;
        }

        // Only JSON gets tokenised. Anything else (HTML, XML, plain text) stays uniform,
        // which is honest: colouring random markup as if it were JSON looks wrong.
        if (!Highlight || code.Length > HighlightLimit || !LooksLikeJson(code))
        {
            Inlines.Add(new Run(code) { Foreground = Foreground });
            return;
        }

        Colorize(code);
    }

    private static bool LooksLikeJson(string text)
    {
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            return c is '{' or '[';
        }

        return false;
    }

    private void Colorize(string text)
    {
        var i = 0;
        var plainStart = 0;

        void FlushPlain(int end)
        {
            if (end > plainStart)
            {
                Inlines!.Add(new Run(text[plainStart..end]) { Foreground = PunctuationBrush ?? Foreground });
            }
        }

        while (i < text.Length)
        {
            var c = text[i];

            if (c == '"')
            {
                var end = ScanString(text, i);

                // A string followed by a colon is an object key, not a value.
                var next = end;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                {
                    next++;
                }

                var isKey = next < text.Length && text[next] == ':';
                FlushPlain(i);
                Inlines!.Add(new Run(text[i..end])
                {
                    Foreground = (isKey ? KeyBrush : StringBrush) ?? Foreground
                });

                i = end;
                plainStart = i;
                continue;
            }

            if (c == '-' || char.IsDigit(c))
            {
                var end = i;
                while (end < text.Length && (char.IsDigit(text[end]) || text[end] is '-' or '+' or '.' or 'e' or 'E'))
                {
                    end++;
                }

                // A bare token must actually start with a number or sign followed by a digit.
                if (char.IsAsciiDigit(c) || (i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])))
                {
                    FlushPlain(i);
                    Inlines!.Add(new Run(text[i..end]) { Foreground = NumberBrush ?? Foreground });
                    i = end;
                    plainStart = i;
                    continue;
                }
            }

            if (c is 't' or 'f' or 'n')
            {
                foreach (var literal in new[] { "true", "false", "null" })
                {
                    if (string.CompareOrdinal(text, i, literal, 0, literal.Length) != 0)
                    {
                        continue;
                    }

                    FlushPlain(i);
                    Inlines!.Add(new Run(literal) { Foreground = LiteralBrush ?? Foreground });
                    i += literal.Length;
                    plainStart = i;
                    break;
                }

                if (plainStart == i)
                {
                    continue;
                }
            }

            i++;
        }

        FlushPlain(text.Length);
    }

    /// <summary>Returns the index just past the closing quote, honouring escapes.</summary>
    private static int ScanString(string text, int start)
    {
        var i = start + 1;
        while (i < text.Length)
        {
            if (text[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (text[i] == '"')
            {
                return i + 1;
            }

            i++;
        }

        return text.Length;
    }
}
