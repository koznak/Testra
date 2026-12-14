using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class ScenarioWorkbench
{
    private async void Failure_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ScenarioStepResultViewModel result } ||
            DataContext is not MainViewModel vm || vm.Scenario.IsBusy ||
            TopLevel.GetTopLevel(this) is not MainWindow shell) return;
        var workspace = vm.WorkspaceId;
        var environment = vm.SelectedEnvironment;
        var scenario = vm.Scenario;
        var index = scenario.Results.IndexOf(result);
        if (index < 0) return;
        var rows = scenario.Results.Take(index + 1).ToArray();
        var steps = rows.Select(r => r.Request).ToArray();
        string Describe(bool local) => string.Join("\n", rows.Take(index).Select((r, i) =>
            $"Prior step {i + 1} · {r.StatusText} · {(r.Passed ? "passed" : "failed")}").Append(
                FailureReview.Describe(steps, index, result.StatusText, result.Assertions, local, result.Evidence, result.TransportFailed)));
        var history = scenario.LastRun is { } runInfo && runInfo.Workspace == workspace
            ? scenario.Baselines.Compare(runInfo, index)
            : "No completed run available for comparison.";
        var facts = Describe(true) + "\n\nHistorical comparison\n" + history;
        var dialog = new Window { Title = "Explain failure", Width = 660, Height = 540,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(18) };
        panel.Children.Add(new SelectableTextBlock { Text = facts, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = $"Temporary body for step {index + 1}. Retry replays all {index + 1} requests, including earlier writes. Checks and the original draft remain unchanged.",
            TextWrapping = TextWrapping.Wrap });
        var body = new TextBox { Text = result.Request.Body, AcceptsReturn = true, MinHeight = 110,
            MaxHeight = 220, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(body);
        var buttons = new WrapPanel();
        foreach (var label in new[] { "Close", "Ask Copilot", "Review retry" })
        {
            if (label == "Ask Copilot" && !shell.HasAssistant) continue;
            var button = new Button { Content = label, Margin = new Thickness(0,0,8,4) };
            button.Click += (_, _) => dialog.Close(label);
            buttons.Children.Add(button);
        }
        panel.Children.Add(buttons);
        dialog.Content = new ScrollViewer { Content = panel };
        var action = await dialog.ShowDialog<string?>(shell);
        bool Current() => workspace == vm.WorkspaceId && environment == vm.SelectedEnvironment &&
            scenario.Results.IndexOf(result) == index && !scenario.IsBusy;
        if (!Current()) return;
        if (action == "Ask Copilot")
        {
            shell.PrepareFailure(result, Describe(false), history);
            return;
        }
        if (action != "Review retry") return;
        var plan = FailureReview.Retry(new(steps), index, body.Text ?? "");
        if (!await shell.ReviewAsync("Review retry", $"{vm.ScenarioEnvironmentLabel}\nEarlier writes can be repeated. Check all destinations and bodies.\n" +
            ScenarioFile.Write(plan), "Continue to approvals") || !Current()) return;
        var run = await scenario.RetryAsync(workspace, environment?.Id, plan, ConfirmOriginAsync);
        if (run == null || !Current()) return;

        var comparison = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 12, Margin = new Thickness(18) };
        void Column(int column, string title, IEnumerable<string> values)
        {
            var view = new ScrollViewer { Content = new SelectableTextBlock
                { Text = title + "\n\n" + string.Join("\n\n", values), TextWrapping = TextWrapping.Wrap } };
            Grid.SetColumn(view, column);
            comparison.Children.Add(view);
        }
        Column(0, "Original", rows.Select(r => $"{r.Name} · {r.StatusText} · {(r.Passed ? "Pass" : "Fail")}"));
        Column(1, "Retry", run.Steps.Select(r => $"{r.Name} · {r.StatusCode} · {r.DurationMs} ms · {(r.Passed ? "Pass" : "Fail")}"));
        await new Window { Title = "Compare retry", Content = comparison, Width = 720, Height = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog(shell);
    }
}
