using Testra.Application.Abstractions.Security;
using Testra.Application.Features.Collections;
using Testra.Domain.Entities;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Scenarios;

public sealed record CollectionRun(ScenarioPlan Plan, IReadOnlyList<ApiRequest> Requests,
    IReadOnlyList<Variable> Variables, Guid? StoredId)
{
    public static CollectionRun Create(Collection collection, ISecretProtector secrets,
        Guid? folder = null, bool stored = true)
    {
        if (folder != null && !collection.Folders.Any(f => f.Id == folder))
            throw new InvalidDataException("Folder not found.");
        var folders = collection.Folders.ToLookup(f => f.ParentFolderId);
        var requests = collection.Requests.ToLookup(r => r.FolderId);
        var ordered = new List<ApiRequest>();
        var steps = new List<ScenarioStep>();
        var visited = new HashSet<Guid?>();
        void Visit(Guid? parent)
        {
            if (!visited.Add(parent)) throw new InvalidDataException("Circular folder hierarchy.");
            var children = folders[parent].Select(f => (f.SortOrder, f.Id, Request: (ApiRequest?)null))
                .Concat(requests[parent].Select(r => (r.SortOrder, r.Id, Request: (ApiRequest?)r)));
            foreach (var child in children.OrderBy(x => x.SortOrder).ThenBy(x => x.Id))
            {
                if (child.Request is not { } request)
                {
                    Visit(child.Id);
                    continue;
                }

                var tests = PostmanTests.Read(request.Body, secrets);
                if (tests?.Warnings.Count > 0)
                    throw new InvalidDataException("Run blocked by unsupported Postman features. Review imported tests or select a compatible folder.");
                var assertions = tests?.Assertions ?? [];
                if (!assertions.Any(a => a.Kind == ScenarioAssertionKind.Status) && request.Body.ResponseContracts.Count == 0)
                    assertions.Add(new(ScenarioAssertionKind.StatusClass, "2xx", null, null));
                var copy = request.CloneDraft();
                if (stored) copy.Auth = RequestCredentialStorage.Unprotect(copy.Auth, secrets);
                ordered.Add(copy);
                steps.Add(new(request.Name, request.Method, request.Url, Pairs(request.QueryParams),
                    Pairs(request.Headers), request.Body.RawContent, assertions, tests?.Captures ?? [],
                    request.Auth.OAuthProfile, request.Body.ResponseContracts));
            }
        }
        Visit(folder);
        if (steps.Count == 0) throw new InvalidDataException("No requests selected.");
        var variables = collection.Variables.Where(v => v.IsEnabled).Select(v => new Variable
        {
            Key = v.Key, IsSecret = v.IsSecret,
            Value = stored && v.IsSecret ? secrets.Unprotect(v.Value) : v.Value
        }).ToList();
        return new(new(steps), ordered, variables, stored ? collection.Id : null);
    }

    private static List<ScenarioPair> Pairs(IEnumerable<KeyValuePairItem> pairs) =>
        pairs.Where(p => p.Enabled).Select(p => new ScenarioPair(p.Key, p.Value)).ToList();
}
