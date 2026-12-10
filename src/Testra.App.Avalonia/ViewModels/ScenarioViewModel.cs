using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Common;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.ViewModels;

public partial class ScenarioViewModel : ObservableObject
{
    private readonly IMediator _mediator;

    public ScenarioViewModel(IMediator mediator)
    {
        _mediator = mediator;
        Steps.CollectionChanged += (_, _) => HasPlan = Steps.Count > 0;
    }

    public ObservableCollection<ScenarioStepViewModel> Steps { get; } = [];

    public ObservableCollection<ScenarioStepResultViewModel> Results { get; } = [];

    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasPlan;
    [ObservableProperty] private string? _summary;

    public bool HasResults => Results.Count > 0;

    public async Task DraftAsync(Guid? environmentId)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Message = "Drafting the plan…";
        try
        {
            var result = await _mediator.SendAsync(new DraftScenarioCommand(Description, environmentId));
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
            OnPropertyChanged(nameof(HasResults));
            Message = result.Value.Notice ?? "Review the plan, then run it.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RunAsync(Guid workspaceId, Guid? environmentId)
    {
        if (IsBusy || Steps.Count == 0)
        {
            return;
        }

        var steps = new List<ScenarioStep>();
        for (var i = 0; i < Steps.Count; i++)
        {
            var built = Steps[i].Build();
            if (!built.Succeeded || built.Value is null)
            {
                Message = $"Step {i + 1}: {built.Error}";
                return;
            }

            steps.Add(built.Value);
        }

        IsBusy = true;
        Message = "Running the plan…";
        try
        {
            var result = await _mediator.SendAsync(new RunScenarioCommand(
                workspaceId,
                environmentId,
                new ScenarioPlan(steps)));
            if (!result.Succeeded || result.Value is null)
            {
                Message = result.Error ?? "The plan could not be run.";
                return;
            }

            Results.Clear();
            foreach (var step in result.Value.Steps)
            {
                Results.Add(ScenarioStepResultViewModel.From(step));
            }

            Summary = result.Value.Summary;
            Message = result.Value.Summary;
            OnPropertyChanged(nameof(HasResults));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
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
        OnPropertyChanged(nameof(HasResults));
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
    [ObservableProperty] private string _assertionText = string.Empty;
    [ObservableProperty] private string _captureText = string.Empty;

    public static ScenarioStepViewModel From(ScenarioStep step) => new()
    {
        Name = step.Name,
        Method = step.Method.ToString().ToUpperInvariant(),
        Url = step.Url,
        QueryText = ScenarioPlanParser.FormatPairs(step.Query),
        HeaderText = ScenarioPlanParser.FormatPairs(step.Headers),
        Body = step.Body,
        AssertionText = ScenarioPlanParser.FormatAssertions(step.Assertions),
        CaptureText = ScenarioPlanParser.FormatCaptures(step.Captures)
    };

    public Result<ScenarioStep> Build() =>
        ScenarioPlanParser.FromEditor(Name, Method, Url, QueryText, HeaderText, Body, AssertionText, CaptureText);
}

public partial class ScenarioStepResultViewModel : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string Method { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public bool Passed { get; init; }
    public string Body { get; init; } = string.Empty;
    public IReadOnlyList<AssertionOutcome> Assertions { get; init; } = [];

    public static ScenarioStepResultViewModel From(ScenarioStepResultDto step) => new()
    {
        Name = step.Name,
        Method = step.Method,
        Url = step.Url,
        Passed = step.Passed,
        Body = string.IsNullOrEmpty(step.BodyPreview) ? "No body." : step.BodyPreview,
        StatusText = step.TransportFailed
            ? "Did not complete"
            : $"{step.StatusCode} · {step.DurationMs} ms",
        Assertions = step.Assertions
    };
}
