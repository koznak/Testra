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
        var dialog = new Window { Title = "Explain failure", Width = 680, Height = 570,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Spacing = 10 };
        void Section(string title, string facts)
        {
            panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(new Border
            {
                Padding = new Thickness(12), CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.Parse("#10808080")),
                Child = new SelectableTextBlock { Text = facts, TextWrapping = TextWrapping.Wrap, LineHeight = 20 }
            });
        }
        Section("Failed checks and inputs", Describe(true));
        Section("Historical comparison", history);
        bool sameEnvironment = scenario.LastRun is { } completed && completed.Workspace == workspace &&
            completed.Environment == environment?.Id;
        var retryNote = index == 0 ? "Retry sends one request." :
            $"Retry sends all {index + 1} requests, including earlier writes.";
        panel.Children.Add(new TextBlock { Text = $"Temporary body · step {index + 1}", FontSize = 15, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = sameEnvironment
            ? $"{retryNote} Checks and the original draft stay unchanged."
            : "Retry unavailable. Select the original environment and reopen the failure.",
            TextWrapping = TextWrapping.Wrap });
        var body = new TextBox { Text = result.Request.Body, AcceptsReturn = true, MinHeight = 110,
            MaxHeight = 220, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(body);
        var buttons = new WrapPanel();
        foreach (var label in new[] { "Close", "Ask Copilot", "Review retry" })
        {
            if (label == "Ask Copilot" && !shell.HasAssistant) continue;
            if (label == "Review retry" && !sameEnvironment) continue;
            var button = new Button { Content = label, Margin = new Thickness(0,0,8,4) };
            button.Classes.Add(label == "Review retry" ? "primary" : "ghost");
            button.Click += (_, _) => dialog.Close(label);
            buttons.Children.Add(button);
        }
        var root = new DockPanel { Margin = new Thickness(20) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        buttons.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(buttons);
        root.Children.Add(new ScrollViewer { Content = panel });
        dialog.Content = root;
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
