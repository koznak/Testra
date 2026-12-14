using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.App.Avalonia.Services;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Common;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.ViewModels;

public partial class ScenarioViewModel : ObservableObject
{
    private readonly IMediator _mediator;
    private readonly IUiDispatcher _ui;
    private CancellationTokenSource? _operation;

    internal ScenarioBaselines Baselines { get; }
    [ObservableProperty] private RunSnapshot? _lastRun;

    public ScenarioViewModel(IMediator mediator, IUiDispatcher ui, ScenarioBaselines baselines)
    {
        Baselines = baselines;
        _mediator = mediator;
        _ui = ui;
        Steps.CollectionChanged += (_, _) => HasPlan = Steps.Count > 0;
        Results.CollectionChanged += (_, _) =>
        {
            if (Results.Count == 0) LastRun = null;
            OnPropertyChanged(nameof(HasResults));
        };
    }

    public ObservableCollection<ScenarioStepViewModel> Steps { get; } = [];

    public ObservableCollection<ScenarioStepResultViewModel> Results { get; } = [];

    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _isDrafting;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRun))]
    private bool _hasPlan;
    [ObservableProperty] private string? _summary;

    public bool IsBusy => IsDrafting || IsRunning;

    public bool CanRun => HasPlan && !IsBusy;

    public bool HasResults => Results.Count > 0;

    public string DraftLabel => IsDrafting ? "Drafting…" : "Draft";

    public string RunLabel => IsRunning ? "Running…" : "Run";

    public Func<IReadOnlyList<ScenarioPlan>, CancellationToken, Task<int?>>? ChoosePart { get; set; }

    internal void CancelStaleDraft()
    {
        if (IsDrafting) _operation?.Cancel();
    }

    // Accumulate on the provider thread so long replies do not flood the UI dispatcher.
    private sealed class DraftProgress(IProgress<int> updates) : IProgress<AiDelta>
    {
        private int _characters;
        private long _nextUpdate;

        public void Report(AiDelta delta)
        {
            _characters += delta.Text.Length;
            var now = Environment.TickCount64;
            if (now < _nextUpdate) return;
            _nextUpdate = now + 100;
            updates.Report(_characters);
        }
    }

    public async Task DraftAsync(Guid? environmentId, Func<DraftContext, CancellationToken, Task<DraftSharing>>? review,
        DraftEvidence? evidence, Func<bool> stillCurrent, Guid workspaceId)
    {
        if (IsBusy)
        {
            return;
        }

        var token = BeginOperation();
        IsDrafting = true;
        Message = "Drafting the plan…";
        try
        {
            var progress = new DraftProgress(new Progress<int>(received =>
            {
                if (IsDrafting && !token.IsCancellationRequested && _operation?.Token == token)
                    Message = $"Receiving draft… {received:N0} characters";
            }));
            var result = await _mediator.SendAsync(new DraftScenarioCommand(Description, environmentId, progress, review, evidence, workspaceId, ChoosePart), token);
            await _ui.RunAsync(() =>
            {
                if (token.IsCancellationRequested || !stillCurrent()) Message = "Draft discarded because the context changed or the operation was cancelled.";
                else ApplyDraft(result);
            });
        }
        catch (OperationCanceledException)
        {
            await _ui.RunAsync(() => Message = "Cancelled.");
        }
        finally
        {
            await _ui.RunAsync(EndOperation);
        }
    }

    public async Task RunAsync(Guid workspaceId, Guid? environmentId, Func<ScenarioApproval, CancellationToken, Task<bool>>? confirmOrigin)
    {
        if (IsBusy || Steps.Count == 0)
        {
            return;
        }

        var plan = BuildPlan();
        if (!plan.Succeeded || plan.Value is null)
        {
            Message = plan.Error;
            return;
        }

        var token = BeginOperation();
        Results.Clear();
        Summary = null;
        Message = "Running the plan…";
        IsRunning = true;
        // Created on the UI thread so each report is posted back here while the run continues.
        var progress = new Progress<ScenarioStepUpdate>(update => ApplyStepUpdate(update, plan.Value.Steps[update.Index]));
        try
        {
            var result = await _mediator.SendAsync(
                new RunScenarioCommand(workspaceId, environmentId, plan.Value, progress, ConfirmOrigin: confirmOrigin, InteractiveOAuth: true),
                token);
            await _ui.RunAsync(() =>
            {
                if (!result.Succeeded || result.Value is null)
                {
                    Message = result.Error ?? "The plan could not be run.";
                    return;
                }

                LastRun = RunSnapshot.Create(workspaceId, environmentId, plan.Value, result.Value);
                Baselines.Remember(LastRun);
                Summary = result.Value.Summary;
                Message = result.Value.Summary;
            });
        }
        catch (OperationCanceledException)
        {
            await _ui.RunAsync(() => Message = "Cancelled.");
        }
        finally
        {
            await _ui.RunAsync(EndOperation);
        }
    }

    internal async Task<ScenarioRunDto?> RetryAsync(Guid workspaceId, Guid? environmentId, ScenarioPlan plan,
        Func<ScenarioApproval, CancellationToken, Task<bool>> confirm)
    {
        if (IsBusy) return null;
        var token = BeginOperation();
        IsRunning = true;
        try
        {
            var result = await _mediator.SendAsync(new RunScenarioCommand(workspaceId, environmentId,
                plan, ConfirmOrigin: confirm, InteractiveOAuth: true), token);
            Message = result.Error ?? result.Value?.Summary;
            return result.Value;
        }
        catch (OperationCanceledException) { Message = "Retry cancelled."; return null; }
        finally { EndOperation(); }
    }

    public Result<ScenarioPlan> BuildPlan()
    {
        if (Steps.Count == 0)
        {
            return Result.Failure<ScenarioPlan>("Add a step before saving or running the scenario.");
        }

        var steps = new List<ScenarioStep>();
        for (var i = 0; i < Steps.Count; i++)
        {
            var built = Steps[i].Build();
            if (!built.Succeeded || built.Value is null)
            {
                return Result.Failure<ScenarioPlan>($"Step {i + 1}: {built.Error}");
            }

            steps.Add(built.Value);
        }

        return Result.Success(new ScenarioPlan(steps));
    }

    public void LoadPlan(ScenarioPlan plan)
    {
        Clear();
        foreach (var step in plan.Steps)
        {
            Steps.Add(ScenarioStepViewModel.From(step));
        }

        Message = "Scenario opened. Review the steps before running.";
    }

    [RelayCommand]
    private void Cancel() => _operation?.Cancel();

    private bool CanClear() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        if (IsBusy)
        {
            return;
        }

        Description = string.Empty;
        Message = null;
        Summary = null;
        Steps.Clear();
        Results.Clear();
    }

    partial void OnIsDraftingChanged(bool value) => OnActivityChanged();

    partial void OnIsRunningChanged(bool value) => OnActivityChanged();

    private void OnActivityChanged()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanRun));
        OnPropertyChanged(nameof(DraftLabel));
        OnPropertyChanged(nameof(RunLabel));
        ClearCommand.NotifyCanExecuteChanged();
    }

    private CancellationToken BeginOperation()
    {
        _operation?.Dispose();
        _operation = new CancellationTokenSource();
        return _operation.Token;
    }

    private void EndOperation()
    {
        foreach (var step in Steps)
        {
            step.IsCurrent = false;
        }

        IsDrafting = false;
        IsRunning = false;
        _operation?.Dispose();
        _operation = null;
    }

    private void ApplyDraft(Result<DraftedScenario> result)
    {
        if (!result.Succeeded || result.Value is null)
        {
            Message = result.Error ?? "The plan could not be drafted.";
            return;
        }

        Steps.Clear();
        foreach (var step in result.Value.Plan.Steps)
        {
            Steps.Add(ScenarioStepViewModel.From(step));
        }

        Results.Clear();
        Summary = null;
        Message = result.Value.Notice ?? "Review the plan, then run it.";
    }

    private void ApplyStepUpdate(ScenarioStepUpdate update, ScenarioStep request)
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsCurrent = update.Result is null && i == update.Index;
        }

        if (update.Result is null)
        {
            Message = $"Running step {update.Index + 1} of {update.Count}…";
            return;
        }

        var firstFailure = !update.Result.Passed && Results.All(step => step.Passed);
        Results.Add(ScenarioStepResultViewModel.From(update.Result, firstFailure, request));
    }
}

public partial class ScenarioStepViewModel : ObservableObject
{
    public IReadOnlyList<string> Methods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];

    [ObservableProperty] private string _name = "Request";
    [ObservableProperty] private string _method = "GET";
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private string _queryText = string.Empty;
    [ObservableProperty] private string _headerText = string.Empty;
    [ObservableProperty] private string _body = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AssertionCountLabel))]
    private string _assertionText = string.Empty;
    [ObservableProperty] private string _captureText = string.Empty;
    [ObservableProperty] private bool _isCurrent;
    [ObservableProperty] private bool _isExpanded;

    [ObservableProperty] private string? _oauthProfile;

    public bool RequiresApproval { get; init; }
    public IReadOnlyList<Testra.Domain.ValueObjects.ResponseContract>? ResponseContracts { get; set; }

    public string AssertionCountLabel
    {
        get
        {
            var count = AssertionText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length;
            return count == 1 ? "1 assertion" : $"{count} assertions";
        }
    }

    public static ScenarioStepViewModel From(ScenarioStep step) => new()
    {
        Name = step.Name,
        Method = step.Method.ToString().ToUpperInvariant(),
        Url = step.Url,
        QueryText = ScenarioPlanParser.FormatPairs(step.Query),
        HeaderText = ScenarioPlanParser.FormatPairs(step.Headers),
        Body = step.Body,
        OauthProfile = step.OAuthProfile,
        RequiresApproval = step.RequiresApproval,
        ResponseContracts = step.ResponseContracts,
        AssertionText = ScenarioPlanParser.FormatAssertions(step.Assertions),
        CaptureText = ScenarioPlanParser.FormatCaptures(step.Captures)
    };

    public Result<ScenarioStep> Build()
    {
        var result = ScenarioPlanParser.FromEditor(Name, Method, Url, QueryText, HeaderText, Body, AssertionText, CaptureText);
        return result.Value is { } step
            ? Result.Success(step with { OAuthProfile = OauthProfile, ResponseContracts = ResponseContracts, RequiresApproval = RequiresApproval })
            : result;
    }
}

public partial class ScenarioStepResultViewModel : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string Method { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public bool Passed { get; init; }
    public bool ExpandResponse { get; init; }
    public StepEvidence? Evidence { get; init; }
    public bool TransportFailed { get; init; }
    public required ScenarioStep Request { get; init; }
    public string Body { get; init; } = string.Empty;
    public IReadOnlyList<AssertionOutcome> Assertions { get; init; } = [];

    public static ScenarioStepResultViewModel From(ScenarioStepResultDto step, bool expandResponse, ScenarioStep request) => new()
    {
        Name = step.Name,
        Method = step.Method,
        Url = step.Url,
        Passed = step.Passed,
        ExpandResponse = expandResponse,
        Evidence = step.Evidence,
        TransportFailed = step.TransportFailed,
        Request = request,
        Body = string.IsNullOrEmpty(step.BodyPreview) ? "No body." : step.BodyPreview,
        StatusText = step.TransportFailed
            ? "Did not complete"
            : $"{step.StatusCode} · {step.DurationMs} ms",
        Assertions = step.Assertions
    };
}
