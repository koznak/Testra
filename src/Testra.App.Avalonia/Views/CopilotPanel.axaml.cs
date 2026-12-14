using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Features.Scenarios;

namespace Testra.App.Avalonia.Views;

public partial class CopilotPanel : UserControl
{
    private MainWindow Shell => (MainWindow)TopLevel.GetTopLevel(this)!;
    private CopilotViewModel Model => (CopilotViewModel)DataContext!;

    public CopilotPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPanelKey, RoutingStrategies.Tunnel);
    }

    public void FocusQuestion() => QuestionBox.Focus();

    private async void OnPanelKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta && e.Key == Key.Enter)
        {
            e.Handled = true;
            await AskAsync();
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (Model.Busy) Model.Cancel();
            else Shell.CloseCopilot();
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Shell.CloseCopilot();
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Model.Cancel();
    private void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        Model.Pinned = false;
        Model.Refresh(true);
    }

    private void Settings_Click(object? sender, RoutedEventArgs e) => Shell.Navigate("Settings");
    private void History_Click(object? sender, RoutedEventArgs e) =>
        Model.SetHistory(((CheckBox)sender!).IsChecked == true);

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatTurn turn }) Model.Delete(turn);
    }

    private void Clear_Click(object? sender, RoutedEventArgs e) => Model.Clear();

    private void Suggest_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string source } button) return;
        var chip = Model.Sources.FirstOrDefault(c => c.Label == source);
        if (chip == null)
        {
            Model.Status = $"No {source.ToLowerInvariant()} available. Open a request or run a scenario, then refresh context.";
            return;
        }
        chip.Included = true;
        Model.Intent = source == "Response" ? AssistantIntent.Suggest : AssistantIntent.Ask;
        Model.Question = button.Content?.ToString() ?? "";
        QuestionBox.Focus();
    }

    private async void Draft_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell.DataContext is not MainViewModel vm || vm.Scenario.IsBusy) return;
        if (Model.Question.Trim() is { Length: > 0 } text)
        {
            if (vm.Scenario.Description.Length > 0 && text != vm.Scenario.Description &&
                !await Shell.ConfirmDescriptionAsync()) return;
            vm.Scenario.Description = text;
        }
        Shell.Navigate("Scenarios");
        Shell.CloseCopilot();
        vm.StatusMessage = "Review your goal and use Draft to build the plan.";
    }

    private async void Fields_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ContextChip chip }) return;
        var window = new Window { Title = "Choose response paths and types", Width = 440, Height = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var choices = chip.Paths.Select(path => new CheckBox { Content = path,
            IsChecked = chip.SelectedPaths?.Contains(path) ?? chip.Included }).ToArray();
        var list = new StackPanel();
        foreach (var choice in choices) list.Children.Add(choice);
        var apply = new Button { Content = "Use selected fields" };
        apply.Click += (_, _) => window.Close(true);
        DockPanel.SetDock(apply, Dock.Bottom);
        window.Content = new DockPanel { Margin = new global::Avalonia.Thickness(14),
            Children = { apply, new ScrollViewer { Content = list } } };
        if (!await window.ShowDialog<bool>(Shell)) return;
        chip.SelectedPaths = choices.Where(c => c.IsChecked == true).Select(c => (string)c.Content!).ToArray();
        chip.Included = chip.SelectedPaths.Length > 0;
        Model.Status = $"Selected {chip.SelectedPaths.Length} response paths. Values excluded.";
    }

    private async void Source_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EvidenceRef source })
        {
            var turn = Model.Turns.FirstOrDefault(t => t.Sources.Any(s => ReferenceEquals(s, source)));
            RequestTabViewModel? target = null;
            turn?.Target?.TryGetTarget(out target);
            ScenarioStepResultViewModel? step = null;
            turn?.RunStep?.TryGetTarget(out step);
            await Shell.ShowSourceAsync(source, target, step);
        }
    }

    private async void Ask_Click(object? sender, RoutedEventArgs e) => await AskAsync();

    internal async Task AskAsync()
    {
        if (Model.Busy) return;
        if (!Model.HasModel) { Shell.Navigate("Settings"); return; }
        if (string.IsNullOrWhiteSpace(Model.Question)) { FocusQuestion(); return; }
        var owner = Shell;
        var vm = (MainViewModel)owner.DataContext!;
        var target = vm.SelectedTab;
        var revision = target?.Revision;
        var environment = vm.SelectedEnvironment;
        var proposal = await Model.AskAsync((request, token) =>
            Dispatcher.UIThread.InvokeAsync(async () => !token.IsCancellationRequested &&
                await owner.ReviewAsync("Review Copilot prompt",
                    $"{request.Model} · {request.Endpoint}\n\nCheck for sensitive data before sharing.\n\n{request.UserPrompt}\n\nSystem instructions\n{request.SystemPrompt}",
                    "Send to model")));
        if (proposal == null || !IsVisible) return;
        Conversation.ScrollIntoView(Model.Turns.Count - 1);
        QuestionBox.Focus();
        if (proposal.Changes.Length > 0 && target != null)
            await ReviewEdits(owner, vm, target, proposal, () => target.Revision == revision &&
                environment == vm.SelectedEnvironment && target == vm.SelectedTab && !target.IsSending &&
                !target.IsDeferred && TopLevel.GetTopLevel(this) == owner);
    }
}
