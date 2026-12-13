using System.Text.RegularExpressions;

namespace Testra.Application.Abstractions.Llm;

public static class AiPrivacy
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(150);
    private static readonly Regex Sensitive = new(
        """(?i)(?<label>["']?(?:authorization|proxy-authorization|cookie|set-cookie|(?:x[-_])?api[-_]?key|password|passwd|secret|client_secret|(?:access_|refresh_|id_)?token)["']?\s*[:=]\s*)(?!"?\{\{)(?:"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|[^\r\n]+)""",
        RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Credentials = new(
        @"(?i)\b(?:Bearer|Basic)\s+(?!\{\{)\S+|\bsk-[\w-]{12,}|(?<=://)[^/\s@]+@", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex QueryValues = new(
        @"([?&][^=\s&?#]+)=((?!\{\{)[^\s&#]*)", RegexOptions.CultureInvariant, Limit);

    public static string Mask(string text)
    {
        var clean = Sensitive.Replace(text, "${label}[redacted]");
        clean = Credentials.Replace(clean, "[redacted]");
        return QueryValues.Replace(clean, "$1=[redacted]");
    }
}
