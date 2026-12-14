using System.Text;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Requests;

// This is a text parser. It never invokes a shell, resolves a file or sends a request.
public sealed record CurlImport(HttpMethodType Method, string Url, List<KeyValuePairItem> Headers, string? Body)
{
    public static CurlImport Parse(string text)
    {
        if (text.Length > 131072) throw new FormatException("The command is too large.");
        var words = Tokenize(text);
        if (words.Count < 2 || words[0] != "curl") throw new FormatException("Paste a curl command.");
        string? url = null, body = null;
        HttpMethodType? method = null;
        var headers = new List<KeyValuePairItem>();
        for (int i = 1; i < words.Count; i++)
        {
            var word = words[i];
            string Next() => ++i < words.Count ? words[i] : throw new FormatException("An option is missing a value.");
            switch (word)
            {
                case "-X" or "--request":
                    var verb = Next();
                    if (!Enum.GetNames<HttpMethodType>().Contains(verb, StringComparer.OrdinalIgnoreCase))
                        throw new FormatException("Unsupported HTTP method.");
                    method = Enum.Parse<HttpMethodType>(verb, true);
                    break;
                case "-H" or "--header":
                    var header = Next();
                    var colon = header.IndexOf(':');
                    if (colon < 1 || header.Contains('\r') || header.Contains('\n') || header.StartsWith('@'))
                        throw new FormatException("Use a literal header in Name: value form.");
                    headers.Add(new() { Key = header[..colon].Trim(), Value = header[(colon + 1)..].Trim(), Enabled = true });
                    break;
                case "-d" or "--data" or "--data-raw" or "--data-binary":
                    if (body != null) throw new FormatException("Only one literal data option is supported.");
                    body = Next();
                    if (body.StartsWith('@') && word != "--data-raw") throw new FormatException("File input is unsupported.");
                    break;
                default:
                    if (word == "--url") word = Next();
                    if (url != null || !Uri.TryCreate(word, UriKind.Absolute, out var uri) ||
                        uri.Scheme is not ("http" or "https") || uri.UserInfo != "")
                        throw new FormatException("Use one HTTP(S) URL with optional -X, -H and -d flags.");
                    url = word;
                    break;
            }
        }
        return new(method ?? (body == null ? HttpMethodType.Get : HttpMethodType.Post),
            url ?? throw new FormatException("Include a URL."), headers, body);
    }

    private static List<string> Tokenize(string text)
    {
        var words = new List<string>();
        var token = new StringBuilder();
        char quote = '\0';
        var started = false;
        text = text.Replace("\\\r\n", " ").Replace("\\\n", " ");
        for (var i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote == '\0' && char.IsWhiteSpace(c))
            {
                if (started) words.Add(token.ToString());
                token.Clear();
                started = false;
                continue;
            }
            started = true;
            if (c == '\\' && quote != '\'')
            {
                if (++i == text.Length) throw new FormatException("Incomplete escape sequence.");
                if (quote == '"' && text[i] is not ('"' or '\\')) token.Append('\\');
                token.Append(text[i]);
            }
            else if (quote == '\0' && c is '\'' or '"') quote = c;
            else if (c == quote) quote = '\0';
            else token.Append(c);
        }
        if (quote != '\0') throw new FormatException("Unclosed quote.");
        if (started) words.Add(token.ToString());
        return words;
    }
}
