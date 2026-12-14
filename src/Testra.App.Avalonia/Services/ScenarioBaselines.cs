using System.Text.Json;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Services;

public sealed class ScenarioBaselines(IAppDataPathProvider paths, ISecretProtector protector)
{
    private readonly List<RunSnapshot> _passing = [];
    private string PathFor(Guid workspace) => Path.Combine(paths.GetRootPath(), $"baselines-{workspace:N}-v1.protected");

    public void Remember(RunSnapshot run)
    {
        if (!run.Passed) return;
        _passing.RemoveAll(run.SamePlan);
        _passing.Insert(0, run);
        if (_passing.Count > 20) _passing.RemoveAt(20);
    }

    private List<RunSnapshot> Read(Guid workspace)
    {
        var file = new FileInfo(PathFor(workspace));
        if (!file.Exists) return [];
        if (file.Length > 4_000_000) throw new InvalidDataException();
        return JsonSerializer.Deserialize<List<RunSnapshot>>(protector.Unprotect(File.ReadAllText(file.FullName)))
            ?? throw new InvalidDataException();
    }

    public RunSnapshot? Pinned(RunSnapshot run) => Read(run.Workspace).FirstOrDefault(run.SamePlan);

    public string Compare(RunSnapshot run, int index)
    {
        try
        {
            var pinned = Pinned(run);
            return run.Compare(pinned ?? _passing.FirstOrDefault(run.SamePlan), index, pinned != null);
        }
        catch (Exception) { return "Protected baseline unavailable. No comparison was made."; }
    }

    public void Update(RunSnapshot run, bool pin)
    {
        if (pin && !run.Passed) throw new InvalidOperationException();
        var list = Read(run.Workspace);
        list.RemoveAll(run.SamePlan);
        if (pin)
        {
            if (list.Count >= 20) throw new InvalidDataException("Baseline limit reached. Remove a pin first.");
            list.Add(run);
        }
        var path = PathFor(run.Workspace);
        if (list.Count == 0) { File.Delete(path); return; }
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, protector.Protect(JsonSerializer.Serialize(list)));
            if (new FileInfo(temp).Length > 4_000_000) throw new InvalidDataException("Protected baseline file too large.");
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}
