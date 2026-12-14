using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class MainWindow
{
    private async void Insights_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { SelectedTab: { LatestResponse: { } response } tab } vm) return;
        if (!tab.ResponseIsCurrent)
        {
            vm.StatusMessage = "Send the current request before using response insights.";
            return;
        }
        var fields = TestDesigner.Fields(response);
        var dialog = new Window { Title = "Response insights", Width = 600, Height = 470,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var content = new DockPanel { Margin = new Thickness(18) };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = fields.Count == 0
            ? "No selectable fields. Large, truncated, sensitive and unsupported values are omitted."
            : "Sampled JSON paths · first array item only. Check values before adding them to a scenario." };
        DockPanel.SetDock(note, Dock.Top);
        content.Children.Add(note);
        var list = new ListBox { ItemsSource = fields.Select(f => $"{f.Path}   =   {f.Expected}").ToArray(),
            SelectedIndex = fields.Count == 0 ? -1 : 0 };
        var footer = new StackPanel { Spacing = 8 };
        var name = new TextBox { PlaceholderText = "Capture variable name", MaxLength = 64 };
        footer.Children.Add(name);
        var actions = new WrapPanel();
        footer.Children.Add(actions);
        DockPanel.SetDock(footer, Dock.Bottom);
        content.Children.Add(footer);
        content.Children.Add(list);
        foreach (var label in new[] { "Assert", "Capture", "Compare", "Ignore path", "Explain", "Generate data" })
        {
            if (!AssistantToggle.IsVisible && label is "Explain" or "Generate data") continue;
            var button = new Button { Content = label, Margin = new Thickness(0,4,6,0),
                IsEnabled = fields.Count > 0 || label is "Compare" or "Explain" };
            button.Click += (_, _) =>
            {
                if (label == "Capture" && !System.Text.RegularExpressions.Regex.IsMatch(name.Text ?? "", "^[a-zA-Z_][a-zA-Z0-9_]*$"))
                { note.Text = "Enter a variable name using letters, digits and underscores."; return; }
                if (list.SelectedIndex >= 0 || label is "Compare" or "Explain") dialog.Close(label);
            };
            actions.Children.Add(button);
        }
        dialog.Content = content;
        var action = await dialog.ShowDialog<string?>(this);
        if (action == null || vm.SelectedTab != tab || !ReferenceEquals(tab.LatestResponse, response)) return;
        var field = fields.ElementAtOrDefault(list.SelectedIndex);
        if (action is "Compare" or "Ignore path")
        {
            var compare = new ResponseComparisonWindow(response, _comparisonBaseline, action == "Ignore path" ? field?.Path : null);
            var assertion = await compare.ShowDialog<ScenarioAssertion?>(this);
            _comparisonBaseline = compare.Baseline;
            if (assertion != null && vm.SelectedTab == tab) vm.AddRequestToScenario(assertion);
        }
        else if (action is "Assert" or "Capture")
        {
            var count = vm.Scenario.Steps.Count;
            vm.AddRequestToScenario(action == "Assert" ? field : null);
            if (action == "Capture" && vm.Scenario.Steps.Count > count)
                vm.Scenario.Steps[^1].CaptureText = $"{field!.Path} -> {name.Text}";
        }
        else
        {
            PrepareSuggestion(action == "Explain" ? $"Explain response status {response.Status} and field {field?.Path}." :
                $"Suggest synthetic test data and edge cases for {field?.Path}. Use fictional values.", "Response");
            var chip = _copilot?.Sources.FirstOrDefault(c => c.Label == "Response");
            if (field != null && chip != null)
                chip.SelectedPaths = chip.Paths.Where(p => p.StartsWith(field.Path + " (", StringComparison.Ordinal)).ToArray();
        }
    }

    internal void PrepareSuggestion(string prompt, params string[] labels)
    {
        OpenCopilot();
        if (_copilot == null) return;
        _copilot.Pinned = false;
        _copilot.Refresh(true);
        _copilot.Intent = AssistantIntent.Suggest;
        _copilot.Question = prompt;
        foreach (var chip in _copilot.Sources.Where(c => labels.Contains(c.Label))) chip.Included = true;
    }
}
