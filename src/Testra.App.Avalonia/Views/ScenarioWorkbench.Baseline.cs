using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Testra.App.Avalonia.ViewModels;

namespace Testra.App.Avalonia.Views;

public partial class ScenarioWorkbench
{
    private async void Baseline_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not MainWindow owner) return;
        var scenario = vm.Scenario;
        var run = scenario.LastRun;
        if (scenario.IsBusy || run == null || run.Workspace != vm.WorkspaceId) return;
        try
        {
            var prior = scenario.Baselines.Pinned(run);
            var dialog = new Window { Title = "Scenario baseline", Width = 560, Height = 400,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 12 };
            void Line(string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
            Line($"Completed {run.Completed:u} · {run.Steps.Length} steps · {(run.Passed ? "Passed" : "Incomplete or failed")}");
            Line(prior == null ? "No pin for this scenario and environment." :
                $"Pinned {prior.Completed:u} · {prior.Id.ToString("N")[..10]}");
            Line("Pin the completed run to compare later failures across restarts. This saves protected status, timing, check outcomes, variable source labels, sampled JSON paths and fingerprints on this device. Only complete passing runs can be pinned.");
            Line("Without a pin, comparisons use the most recent matching pass in this session.");
            var actions = new WrapPanel();
            void Choice(string label, bool pin)
            {
                var button = new Button { Content = label, Margin = new Thickness(0,0,8,0) };
                button.Click += (_, _) => dialog.Close(pin);
                actions.Children.Add(button);
            }
            if (run.Passed && prior?.Id != run.Id) Choice(prior == null ? "Pin passing run" : "Replace pin", true);
            if (prior != null) Choice("Remove pin", false);
            var cancel = new Button { Content = "Close", IsCancel = true };
            cancel.Click += (_, _) => dialog.Close();
            actions.Children.Add(cancel);
            panel.Children.Add(actions);
            dialog.Content = new ScrollViewer { Content = panel };
            if (await dialog.ShowDialog<bool?>(owner) is not bool pin || run != scenario.LastRun ||
                vm.WorkspaceId != run.Workspace || scenario.IsBusy) return;
            scenario.Baselines.Update(run, pin);
            scenario.Message = pin ? "Passing run pinned for this scenario and environment." : "Saved pin removed.";
        }
        catch (Exception) { scenario.Message = "Could not access protected baselines. Check local storage and the 20-pin workspace limit."; }
    }
}
