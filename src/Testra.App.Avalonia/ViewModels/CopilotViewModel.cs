using System.Collections.ObjectModel;
using Testra.App.Avalonia.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.ViewModels;

public sealed partial class ContextChip(EvidenceRef evidence) : ObservableObject
{
    public EvidenceRef Evidence { get; } = evidence;
    public string Label => Evidence.Source;
    public string[] Paths { get; } = evidence.Source == "Response"
        ? evidence.Text.Split('\n').Skip(1).Where(s => s.StartsWith('$')).ToArray() : [];
    public bool HasPaths => Paths.Length != 0;
    public string[]? SelectedPaths { get; set; }
    public EvidenceRef SelectedEvidence => SelectedPaths is null ? Evidence :
        Evidence with { Text = Evidence.Text.Split('\n')[0] + "\n" + string.Join("\n", SelectedPaths) };
    [ObservableProperty] private bool _included;
}

public sealed record ChatTurn(string Question, string Answer, EvidenceRef[] Sources, Guid Snapshot)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public WeakReference<RequestTabViewModel>? Target { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public WeakReference<ScenarioStepResultViewModel>? RunStep { get; init; }
}

public sealed partial class CopilotViewModel(MainViewModel workspace, IMediator mediator, WorkspaceAiPolicy policy, ConversationStore store)
    : ObservableObject
{
    private CancellationTokenSource? _pending;
    private bool _historyUnreadable;
    private Guid _snapshot;
    private WeakReference<RequestTabViewModel>? _target;
    private long? _revision;
    private WeakReference<ScenarioStepResultViewModel>? _runStep;
    private Guid _workspace;
    public ObservableCollection<ChatTurn> Turns { get; } = [];
    public ObservableCollection<ContextChip> Sources { get; } = [];
    public IReadOnlyList<AssistantIntent> Modes => policy.For(workspace.WorkspaceId).AllowEdits
        ? [AssistantIntent.Ask, AssistantIntent.Suggest, AssistantIntent.Edit]
        : [AssistantIntent.Ask, AssistantIntent.Suggest];
    [ObservableProperty] private AssistantIntent _intent;
    [ObservableProperty] private string _question = "";
    [ObservableProperty] private string _contextTitle = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _canRetry;
    [ObservableProperty] private bool _pinned;
    public bool Idle => !Busy;
    public bool Empty => Turns.Count == 0;
    public bool HasSources => Sources.Count != 0;
    public bool HasModel => workspace.ModelReady;
    public string Model => workspace.ModelLabel;
    public bool Current(Guid id) => _snapshot == id && workspace.WorkspaceId == _workspace;
    [ObservableProperty] private bool _remember;

    public void SetHistory(bool enabled)
    {
        try
        {
            store.Save(_workspace, enabled ? Turns : null);
            _historyUnreadable = false;
            Remember = enabled;
            Status = enabled ? "Protected history enabled for this workspace." : "Saved history deleted.";
        }
        catch (Exception)
        {
            Status = "History update failed. Previously saved messages may remain.";
            OnPropertyChanged(nameof(Remember));
        }
    }

    private void Persist()
    {
        if (!Remember || _historyUnreadable) return;
        try { store.Save(_workspace, Turns); }
        catch (Exception) { Status = "Could not update history. Previously saved messages may remain."; }
    }

    public void Delete(ChatTurn turn)
    {
        if (!Turns.Remove(turn)) return;
        Pinned = false;
        Refresh(true);
        OnPropertyChanged(nameof(Empty));
        Persist();
    }

    partial void OnBusyChanged(bool value) => OnPropertyChanged(nameof(Idle));
    partial void OnPinnedChanged(bool value)
    {
        if (!value) Refresh();
    }

    public void Refresh(bool force = false)
    {

        if (_workspace != workspace.WorkspaceId)
        {
            _workspace = workspace.WorkspaceId;
            Turns.Clear();
            Remember = false;
            _historyUnreadable = false;
            try
            {
                if (store.Read(_workspace) is { } saved)
                {
                    Remember = true;
                    foreach (var savedTurn in saved) Turns.Add(savedTurn);
                }
            }
            catch (Exception) { Remember = true; _historyUnreadable = true; }
            Question = "";
            Intent = AssistantIntent.Ask;
            Pinned = false;
            OnPropertyChanged(nameof(Empty));
            OnPropertyChanged(nameof(Modes));
        }
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(HasModel));
        if (Pinned && !force) return;
        Cancel();
        _snapshot = Guid.NewGuid();
        Sources.Clear();
        Status = _historyUnreadable ? "Cannot read local history. Disable history to delete it." : "";
        CanRetry = false;
        var tab = workspace.SelectedTab;
        _target = tab == null ? null : new(tab);
        _revision = tab?.Revision;
        ContextTitle = tab is { IsDeferred: false } ? tab.Name : "No active request";
        void Add(string name, string? text)
        {
            if (!string.IsNullOrWhiteSpace(text) && text.Length <= 12000)
                Sources.Add(new(new EvidenceRef(Sources.Count + 1, name, text)));
        }
        if (tab is { IsDeferred: false } && !string.IsNullOrWhiteSpace(tab.Url))
        {
            var snapshot = DraftEvidence.Capture(tab.RequestId, tab.Method, tab.Url, tab.ResponseContracts, tab.ResponseIsCurrent ? tab.LatestResponse : null);
            Add("Request", snapshot.Request);
            Add("Response", snapshot.Response);
            Add("Schema", snapshot.Schema);
            var collection = workspace.CollectionTree.FirstOrDefault(c => c.Id == tab.CollectionId);
            if (collection != null)
                Add("Collection", $"{collection.Name} · top-level entries: " +
                    string.Join(", ", collection.Children.Take(20).Select(c => $"{c.MethodLabel} {c.Name}")));
        }
        var results = workspace.Scenario.Results;
        var focus = results.Take(8).FirstOrDefault(step => !step.Passed) ?? results.FirstOrDefault();
        _runStep = focus == null ? null : new(focus);
        if (workspace.Scenario.Results.Count != 0)
            Add("Last run", string.Join("\n", workspace.Scenario.Results.Take(8).Select((s, i) =>
                $"Step {i + 1}: {s.Method} {s.StatusText}, {s.Assertions.Count(a => !a.Passed)} failed checks")));
        if (Turns.LastOrDefault() is { } turn)
            Add("Last answer", turn.Answer);
        OnPropertyChanged(nameof(HasSources));
    }

    internal void AttachFailure(ScenarioStepResultViewModel result, string diagnosis, string history)
    {
        _runStep = new(result);
        Sources.Add(new(new EvidenceRef(Sources.Count + 1, "Failure", diagnosis)) { Included = true });
        Sources.Add(new(new EvidenceRef(Sources.Count + 1, "Baseline", history)) { Included = true });
        OnPropertyChanged(nameof(HasSources));
    }

    public void Clear()
    {
        Cancel();
        Turns.Clear();
        Question = "";
        Pinned = false;
        Refresh(true);
        OnPropertyChanged(nameof(Empty));
        Persist();
    }

    public void Cancel() => _pending?.Cancel();

    public async Task<AssistantProposal?> AskAsync(Func<AiRequest, CancellationToken, Task<bool>> review)
    {
        if (Busy || Question.Trim().Length == 0) return null;
        var snapshot = _snapshot;
        var question = Question.Trim();
        var evidence = Sources.Where(c => c.Included).Select(c => c.SelectedEvidence).ToArray();
        var intent = Intent;
        if (intent == AssistantIntent.Edit && workspace.SelectedTab?.Revision != _revision)
        {
            Refresh(true);
            Status = "Request changed. Review and select the refreshed context.";
            return null;
        }
        if (intent == AssistantIntent.Edit && (Pinned || !evidence.Any(e => e.Source == "Request")))
        {
            Status = "Unpin and select Request to propose edits to the active tab.";
            return null;
        }
        using var operation = new CancellationTokenSource();
        _pending = operation;
        Busy = true;
        CanRetry = false;
        Status = "Preparing preview…";
        try
        {
            var result = await mediator.SendAsync(new AssistantTask(_workspace, intent, question, evidence,
                async (prompt, token) =>
                {
                    var approved = await review(prompt, token);
                    if (approved && Current(snapshot)) Status = "Waiting for the model…";
                    return approved;
                }), operation.Token);
            if (!Current(snapshot) || operation.IsCancellationRequested) return null;
            if (result.Value is not { } proposal)
            {
                Status = result.Error ?? "No answer received.";
                CanRetry = true;
                return null;
            }
            Turns.Add(new(AiPrivacy.Mask(question), AiPrivacy.Mask(proposal.Answer),
                proposal.Evidence.Distinct().Select(id => evidence.Single(e => e.Id == id))
                    .Select(e => e with { Text = AiPrivacy.Mask(e.Text) }).ToArray(), snapshot) { Target = _target, RunStep = _runStep });
            while (Turns.Count > 30) Turns.RemoveAt(0);
            Question = "";
            Status = proposal.Warning ?? (evidence.Length == 0 ? "No workspace context shared." : "");
            OnPropertyChanged(nameof(Empty));
            if (Sources.LastOrDefault()?.Label == "Last answer") Sources.RemoveAt(Sources.Count - 1);
            Sources.Add(new(new EvidenceRef(Sources.Count + 1, "Last answer", Turns[^1].Answer)));
            OnPropertyChanged(nameof(HasSources));
            Persist();
            return proposal;
        }
        catch (OperationCanceledException) { Status = "Cancelled."; return null; }
        catch (Exception) { Status = "No answer received. Check the model connection."; CanRetry = true; return null; }
        finally
        {
            _pending = null;
            Busy = false;
        }
    }
}
