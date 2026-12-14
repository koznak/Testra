using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Responses;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;

namespace Testra.App.Avalonia.Views;

public partial class MainWindow
{
    private async void Studio_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { SelectedTab: { IsDeferred: false } tab } vm || vm.Scenario.IsBusy) return;
        Navigate("API client");
        if (string.IsNullOrWhiteSpace(tab.Url) || tab.AuthType != AuthType.None || tab.BodyMode == BodyMode.FormUrlEncoded)
        {
            vm.StatusMessage = "Test Studio needs a URL, explicit headers and a text or empty body.";
            return;
        }
        var request = MainViewModel.CreateScenarioRequest(tab) with { Assertions = [] };
        var response = tab.ResponseIsCurrent ? tab.LatestResponse : null;
        var baseline = _comparisonBaseline;
        var revision = tab.Revision;
        var workspace = vm.WorkspaceId;
        var environment = vm.SelectedEnvironment;
        var cases = await Task.Run(() => TestDesigner.Generate(request, response,
            baseline != null && response != null && baseline.Body.Length + response.Body.Length < 524288
                ? ResponseComparer.Compare(baseline, response, new HashSet<string>(), []) : null));
        bool Current() => vm.SelectedTab == tab && tab.Revision == revision && workspace == vm.WorkspaceId &&
            environment == vm.SelectedEnvironment && !vm.Scenario.IsBusy;
        if (!Current()) return;

        var dialog = new Window { Width = 840, Height = 650, MinWidth = 580, MinHeight = 450,
            Title = "Test Studio", WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var root = new DockPanel { Margin = new Thickness(20) };
        var rows = new StackPanel { Spacing = 10 };
        var selected = new List<(CheckBox Box, TextBox Rules, TestCaseDraft Item)>();
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var actions = new WrapPanel();
        var top = new StackPanel { Spacing = 8, Margin = new Thickness(0,0,0,12) };
        top.Children.Add(new TextBlock { Text = "Generate tests", FontSize = 22, FontWeight = FontWeight.SemiBold });
        top.Children.Add(new TextBlock { Text = $"{vm.ScenarioEnvironmentLabel}   ·   {request.Method} {request.Url}",
            TextTrimming = TextTrimming.CharacterEllipsis });
        top.Children.Add(summary);
        if (response == null && tab.LatestResponse != null) top.Children.Add(new TextBlock
            { Text = "Request or environment changed. Send again to include the latest response." });
        if (response is not null) top.Children.Add(new TextBlock { Text = response.Truncated || response.Body.Length > 262144
            ? "Large or truncated response. JSON fields omitted." : "JSON samples use bounded paths and the first array item." });
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        var footer = new StackPanel { Spacing = 8, Children = { status, actions } };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = rows });
        void Update()
        {
            var count = selected.Where(x => x.Box.IsChecked == true).Sum(x => x.Item.Plan.Steps.Count);
            var effects = request.Method is HttpMethodType.Get or HttpMethodType.Head ? "Read requests" : "May change server data";
            summary.Text = $"{count} {(count == 1 ? "request" : "requests")} selected   ·   {effects}   ·   Review assumptions before running";
        }
        foreach (var group in cases.GroupBy(c => c.Group))
        {
            rows.Children.Add(new TextBlock { Text = group.Key, FontSize = 16, FontWeight = FontWeight.SemiBold });
            foreach (var item in group)
            {
                var step = item.Plan.Steps[^1];
                var box = new CheckBox { Content = item.Change + "   ·   " + item.Evidence.Kind };
                var rules = new TextBox { Text = ScenarioPlanParser.FormatAssertions(step.Assertions),
                    AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 110 };
                var body = new StackPanel { Spacing = 5 };
                body.Children.Add(box);
                body.Children.Add(new TextBlock { Text = item.Evidence.Location + "   ·   " + item.Evidence.Reason,
                    TextWrapping = TextWrapping.Wrap });
                if (step.Body != request.Body)
                    body.Children.Add(new Expander { Header = "Payload changes", Content = new SelectableTextBlock {
                        Text = "Before\n" + request.Body + "\nAfter\n" + step.Body, TextWrapping = TextWrapping.Wrap } });
                body.Children.Add(rules);
                rows.Children.Add(new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(8),
                    Background = this.FindResource("TestraBgElevatedBrush") as IBrush ?? new SolidColorBrush(Color.Parse("#10808080")), Child = body });
                selected.Add((box, rules, item));
                box.IsCheckedChanged += (_, _) => Update();
            }
        }
        Update();
        void Action(string label, Func<Task> execute)
        {
            var button = new Button { Content = label, Margin = new Thickness(0,4,8,0) };
            button.Click += async (_, _) =>
            {
                if (!Current()) { status.Text = "Context changed. Reopen Test Studio."; return; }
                try { await execute(); }
                catch (InvalidDataException ex) { status.Text = ex.Message; }
                catch (Exception) { status.Text = "Unable to complete the action. Check the destination and request."; }
            };
            actions.Children.Add(button);
        }
        List<TestCaseDraft> Selection()
        {
            var result = new List<TestCaseDraft>();
            foreach (var (box, rules, item) in selected.Where(x => x.Box.IsChecked == true))
            {
                var checks = ScenarioPlanParser.ParseAssertions(rules.Text);
                if (!checks.Succeeded || checks.Value is not { Count: > 0 })
                    throw new InvalidDataException(checks.Error ?? "Each selected case needs an expectation.");
                var steps = item.Plan.Steps.ToArray();
                steps[^1] = steps[^1] with { Assertions = checks.Value };
                result.Add(item with { Plan = new(steps) });
            }
            if (result.Count == 0) throw new InvalidDataException("Select a case first.");
            return result;
        }
        Action("Open in Scenarios", async () =>
        {
            var steps = Selection().SelectMany(c => c.Plan.Steps).ToArray();
            if (steps.Length > ScenarioPlanParser.MaxSteps) throw new InvalidDataException("Export a suite for more than eight requests.");
            var plan = new ScenarioPlan(steps);
            var preview = ScenarioFile.Write(plan);
            if (!ScenarioFile.Read(preview).Succeeded) throw new InvalidDataException("Check the URL and request fields.");
            if (!await ReviewAsync("Review generated scenario", "Replace the current scenario? No requests will run.\n" + preview,
                "Open draft", dialog) || !Current()) return;
            vm.Scenario.LoadPlan(plan);
            dialog.Close();
            Navigate("Scenarios");
        });
        Action("Export suite", async () =>
        {
            var files = StudioSuite.Build(Selection());
            var preview = string.Join("\n", files.Select(f => f.Key + "\n" + f.Value));
            if (!await ReviewAsync("Review suite files", "Check for literal secrets. Use {{variables}} before sharing.\n" +
                preview, "Choose folder", dialog) || !Current()) return;
            var folder = (await dialog.StorageProvider.OpenFolderPickerAsync(new() { AllowMultiple = false }))
                .FirstOrDefault()?.TryGetLocalPath();
            if (folder == null) return;
            var path = Path.Combine(folder, "testra-" + Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(path);
            foreach (var file in files)
            {
                await using var stream = new FileStream(Path.Combine(path, file.Key), FileMode.CreateNew, FileAccess.Write);
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(file.Value);
            }
            status.Text = "Saved suite to " + path;
        });
        Action("Review CI example", async () =>
        {
            await ReviewAsync("CI template · copy and adapt", StudioSuite.CiExample, "Done", dialog);
        });
        if (AssistantToggle.IsVisible) Action("Suggest with AI", () =>
        {
            dialog.Close();
            OpenCopilot();
            if (_copilot != null)
            {
                _copilot.Pinned = false;
                _copilot.Refresh(true);
                _copilot.Intent = AssistantIntent.Suggest;
                _copilot.Question = "Suggest meaningful combinations and business cases for this API. Separate documented expectations from assumptions and unsupported checks.";
                foreach (var chip in _copilot.Sources.Where(c => c.Label is "Request" or "Schema")) chip.Included = true;
            }
            return Task.CompletedTask;
        });
        dialog.Content = root;
        await dialog.ShowDialog(this);
    }
}
