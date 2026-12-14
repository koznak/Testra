using Testra.Domain.Entities;
using Testra.Domain.Services;

namespace Testra.Application.Features.Scenarios;

// Per-dispatch metadata only. Never retain a variable value, resolved URL or response body.
public sealed class StepEvidence
{
    private readonly List<string> _sources = [];
    public IReadOnlyList<string> Sources => _sources;
    public string? OriginFingerprint { get; private set; }
    internal void RecordOrigin(Uri origin) => OriginFingerprint = Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            origin.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped))));
    public bool Limited { get; private set; }

    public void Record(string name, string source)
    {
        if (_sources.Count >= 32) { Limited = true; return; }
        var label = DraftEvidence.SafeName(name) ? name : "[variable]";
        var line = $"{label} · {source}";
        if (!_sources.Contains(line, StringComparer.OrdinalIgnoreCase)) _sources.Add(line);
    }

    public void Observe(VariableResolutionContext context, IEnumerable<Variable>? runtime,
        IEnumerable<Variable> environment, IEnumerable<Variable> collection)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        context.OnLookup = (key, found) =>
        {
            if (seen.Count >= 32) { Limited = true; return; }
            if (!seen.Add(key)) return;
            bool Has(IEnumerable<Variable>? vars) => vars?.Any(v => v.IsEnabled &&
                string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase)) == true;
            Record(key, !found ? "unresolved" : Has(runtime) ? "runtime" :
                Has(environment) ? "environment" : Has(collection) ? "collection" : "global");
        };
    }
}
