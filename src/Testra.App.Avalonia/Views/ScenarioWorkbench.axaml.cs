using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class ScenarioWorkbench : UserControl
{
    public ScenarioWorkbench()
    {
        InitializeComponent();
    }

    private async void DraftScenario_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.DraftScenarioCommand.CanExecute(null))
        {
            vm.Scenario.ChoosePart = ChoosePartAsync;
            await vm.DraftScenarioCommand.ExecuteAsync(
                (Func<DraftContext, CancellationToken, Task<DraftSharing>>)ReviewDraftAsync);
        }
    }

    private Task<int?> ChoosePartAsync(IReadOnlyList<ScenarioPlan> parts, CancellationToken token) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (token.IsCancellationRequested || TopLevel.GetTopLevel(this) is not Window owner) return (int?)null;
            var dialog = new Window { Title = "Split oversized draft", Width = 500, Height = 410,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
            panel.Children.Add(new TextBlock { Text = "The draft exceeds eight steps. Load one independent part or revise the goal. Other parts will not be saved.",
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
            foreach (var (index, plan) in parts.Index())
            {
                var button = new Button { Content = $"Part {index + 1} · {plan.Steps.Count} steps · {plan.Steps.First().Name}" };
                button.Click += (_, _) => dialog.Close((int?)index);
                panel.Children.Add(button);
            }
            var cancel = new Button { Content = "Revise goal", IsCancel = true };
            cancel.Click += (_, _) => dialog.Close(null);
            panel.Children.Add(cancel);
            dialog.Content = new ScrollViewer { Content = panel };
            return await dialog.ShowDialog<int?>(owner);
        });

    private Task<DraftSharing> ReviewDraftAsync(DraftContext context, CancellationToken token) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (token.IsCancellationRequested || TopLevel.GetTopLevel(this) is not Window owner)
                return DraftSharing.Cancel;

            var dialog = new Window
            {
                Title = "Review AI draft", Width = 680, Height = 570, MinWidth = 390, MinHeight = 360,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var names = new CheckBox
            {
                Content = "Include enabled environment variable names", IsVisible = context.HasNames,
                IsChecked = context.HasNames
            };
            var route = new CheckBox { Content = "Include active request method, URL path and contract statuses",
                IsVisible = context.Evidence?.Request != null };
            var response = new CheckBox { Content = "Include last response status and sampled field names",
                IsVisible = context.Evidence?.Response != null };
            var schema = new CheckBox { Content = "Include documented response field names and types",
                IsVisible = context.Evidence?.Schema != null };
            DraftSharing Selection() =>
                (names.IsChecked == true ? DraftSharing.IncludeNames : DraftSharing.DescriptionOnly)
                | (schema.IsChecked == true ? DraftSharing.Schema : DraftSharing.Cancel)
                | (route.IsChecked == true ? DraftSharing.Request : DraftSharing.Cancel)
                | (response.IsChecked == true ? DraftSharing.Response : DraftSharing.Cancel);
            var prompt = new SelectableTextBlock { TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
            void Refresh()
            {
                var request = context.Select(Selection())!;
                prompt.Text = $"{request.UserPrompt}\n\nSystem instructions\n{request.SystemPrompt}";
            }
            Refresh();
            schema.IsCheckedChanged += (_, _) => Refresh();
            route.IsCheckedChanged += (_, _) => Refresh();
            response.IsCheckedChanged += (_, _) => Refresh();
            names.IsCheckedChanged += (_, _) => Refresh();

            var header = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 12), Children =
            {
                new SelectableTextBlock { Text = $"{context.DescriptionOnly.Model} · {context.DescriptionOnly.Endpoint}",
                    TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                new TextBlock { Text = "Review the text below for sensitive data. Automatic masking can miss secrets. A successful draft replaces the current plan. No API tests will run.",
                    TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                names, route, schema, response
            }};
            var approve = new Button { Content = "Send to model", Classes = { "primary" } };
            var cancel = new Button { Content = "Cancel", IsCancel = true };
            approve.Click += (_, _) => dialog.Close(Selection());
            cancel.Click += (_, _) => dialog.Close(DraftSharing.Cancel);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0),
                Children = { cancel, approve } };
            DockPanel.SetDock(header, Dock.Top);
            DockPanel.SetDock(actions, Dock.Bottom);
            dialog.Content = new DockPanel { Margin = new Thickness(20),
                Children = { actions, header, new ScrollViewer { Content = prompt } } };
            using var registration = token.Register(() => Dispatcher.UIThread.Post(() =>
            {
                if (dialog.IsVisible) dialog.Close(DraftSharing.Cancel);
            }));
            return await dialog.ShowDialog<DraftSharing>(owner);
        });

    private async void RunScenario_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && viewModel.RunScenarioCommand.CanExecute(null))
        {
            await viewModel.RunScenarioCommand.ExecuteAsync(
                (Func<ScenarioApproval, CancellationToken, Task<bool>>)ConfirmOriginAsync);
        }
    }

    private Task<bool> ConfirmOriginAsync(ScenarioApproval approval, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (cancellationToken.IsCancellationRequested || TopLevel.GetTopLevel(this) is not Window owner)
            {
                return false;
            }

            if (DataContext is not MainViewModel vm || approval.WorkspaceId != vm.WorkspaceId ||
                approval.EnvironmentId != vm.SelectedEnvironment?.Id) return false;
            var approve = new Button { Content = "Send request" };
            var cancel = new Button { Content = "Cancel", IsCancel = true };
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
            };
            buttons.Children.Add(cancel);
            buttons.Children.Add(approve);
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
            panel.Children.Add(new TextBlock
            {
                Text = $"{(approval.Generated ? "AI draft" : "Scenario")} · Step {approval.Step} of {approval.Total}\n\n" +
                        $"Send {approval.Method.ToString().ToUpperInvariant()} to {approval.Origin}?\n" +
                        $"Environment: {(DataContext as MainViewModel)?.SelectedEnvironment?.Name ?? "None"}",
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
            });
            panel.Children.Add(buttons);
            var dialog = new Window
            {
                Title = "Confirm scenario destination",
                Width = 460,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = panel
            };
            approve.Click += (_, _) => dialog.Close(true);
            cancel.Click += (_, _) => dialog.Close(false);
            using var registration = cancellationToken.Register(() =>
                Dispatcher.UIThread.Post(() => { if (dialog.IsVisible) dialog.Close(false); }));
            return await dialog.ShowDialog<bool>(owner);
        });

    private async void OpenScenario_Click(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as MainViewModel)?.Scenario is not { IsBusy: false } scenario) return;
        if (TopLevel.GetTopLevel(this) is not { StorageProvider: var storage }) return;
        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open scenario",
                FileTypeFilter = [new FilePickerFileType("Testra scenario") { Patterns = ["*.testra.json"] }]
            });
            if (files.Count == 0 || scenario.IsBusy) return;

            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var result = ScenarioFile.Read(await reader.ReadToEndAsync());
            if (scenario.IsBusy) return;
            if (result.Succeeded && result.Value is { } plan)
            {
                scenario.LoadPlan(plan);
            }
            else
            {
                scenario.Message = result.Error;
            }
        }
        catch (IOException)
        {
            scenario.Message = "The scenario file could not be opened.";
        }
        catch (UnauthorizedAccessException)
        {
            scenario.Message = "Access to the scenario file was denied.";
        }
    }

    private async void SaveScenario_Click(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as MainViewModel)?.Scenario is not { IsBusy: false } scenario) return;
        var result = scenario.BuildPlan();
        if (!result.Succeeded || result.Value is not { } plan)
        {
            scenario.Message = result.Error;
            return;
        }

        if (TopLevel.GetTopLevel(this) is not { StorageProvider: var storage }) return;
        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save scenario",
                SuggestedFileName = "scenario.testra.json",
                FileTypeChoices = [new FilePickerFileType("Testra scenario") { Patterns = ["*.testra.json"] }]
            });
            if (file is null) return;

            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await using (var writer = new StreamWriter(stream))
            {
                await writer.WriteAsync(ScenarioFile.Write(plan));
            }

            scenario.Message = "Scenario saved. Review the file for literal credentials before sharing.";
        }
        catch (IOException)
        {
            scenario.Message = "The scenario file could not be saved.";
        }
        catch (UnauthorizedAccessException)
        {
            scenario.Message = "Access to the scenario file was denied.";
        }
    }
}
