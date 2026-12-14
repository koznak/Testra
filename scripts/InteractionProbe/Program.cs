using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Features.Settings;
using Testra.Application.Features.Responses;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Features.Scenarios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Testra.App.Avalonia;
using Testra.App.Avalonia.ViewModels;

internal static class Program
{
    private static int _approvedCalls;
    private static volatile bool _historical;
    private static int _modelCalls;
    private static string? _outbound;

    [STAThread]
    public static int Main()
    {
        var home = Directory.CreateTempSubdirectory("testra-ui-");
        Environment.SetEnvironmentVariable("TESTRA_DATA_HOME", home.FullName);
        Environment.SetEnvironmentVariable("TESTRA_OAUTH_PROFILES", null);
        Environment.SetEnvironmentVariable("TESTRA_AI_ALLOWED_ORIGINS", null);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        var server = builder.Build();
        server.Urls.Add("http://127.0.0.1:0");
        var large = new { text = new string('x', 512 * 1024) };
        server.MapPost("/correct", async (HttpContext context) =>
        {
            if (_historical) return Results.StatusCode(201);
            Interlocked.Increment(ref _approvedCalls);
            using var reader = new StreamReader(context.Request.Body);
            return Results.StatusCode(await reader.ReadToEndAsync() == "valid" ? 201 : 422);
        });
        server.MapGet("/approved", () => new { count = Interlocked.Increment(ref _approvedCalls) });
        server.MapGet("/small", () => new { id = 7 });
        server.MapGet("/large", () => large);
        server.MapPost("/redirect/chat/completions", () =>
            Microsoft.AspNetCore.Http.Results.Redirect("/v1/chat/completions", preserveMethod: true));
        server.MapPost("/pending/chat/completions", async (HttpContext context) =>
        {
            context.Response.ContentType = "text/event-stream";
            await context.Response.WriteAsync("data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n");
            await context.Response.Body.FlushAsync();
            await Task.Delay(15000, context.RequestAborted);
        });
        server.MapPost("/stream/chat/completions", async (HttpContext context) =>
        {
            using var request = await JsonDocument.ParseAsync(context.Request.Body);
            if (!request.RootElement.GetProperty("stream").GetBoolean()) throw new InvalidOperationException();
            context.Response.ContentType = "text/event-stream";
            foreach (var part in new[] { "o", "k" })
            {
                var chunk = JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = part } } } });
                await context.Response.WriteAsync($"data: {chunk}\n\n");
                await context.Response.Body.FlushAsync();
            }
            await context.Response.WriteAsync("data: [DONE]\n\n");
        });
        server.MapPost("/v1/chat/completions", async (Microsoft.AspNetCore.Http.HttpRequest request) =>
        {
            using var reader = new StreamReader(request.Body);
            _outbound = await reader.ReadToEndAsync();
            var content = _outbound.Contains("edit-fixture") ?
                """{"version":1,"answer":"Prepared edits.","evidence":[1],"changes":[{"field":"name","value":"Edited"},{"field":"method","value":"PATCH"}],"warning":null}""" :
                _outbound.Contains("Help a developer") ?
                """{"version":1,"answer":"The selected operation reads the fixture.","evidence":[1],"changes":[],"warning":null}""" :
                Interlocked.Increment(ref _modelCalls) == 1
                ? JsonSerializer.Serialize(new { steps = new[] { new { method = "GET", url = server.Urls.Single() + "/approved" } } })
                : """{"steps":[]}""";
            return new { choices = new[] { new { message = new { content } } } };
        });
        server.StartAsync().GetAwaiter().GetResult();
        try
        {
            return Testra.App.Avalonia.Program.BuildAvaloniaApp()
                .AfterSetup(_ => Dispatcher.UIThread.Post(() => Measure(server.Urls.Single())))
                .StartWithClassicDesktopLifetime([]);
        }
        finally
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Console.Error.WriteLine($"Disposable workspace: {home.FullName}");
        }
    }

    private static async void Measure(string origin)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) throw new InvalidOperationException();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while (desktop.MainWindow?.DataContext is not MainViewModel { StatusMessage: "Ready" })
                await Task.Delay(50, timeout.Token);
            var window = desktop.MainWindow!;
            var vm = (MainViewModel)window.DataContext!;
            vm.WorkbenchMode = WorkbenchMode.Home;
            await Frame(window, timeout.Token);
            SavePreview(window, "home");
            if (window.GetVisualDescendants().Any(c => c.Name == "RequestResponseGrid"))
                throw new InvalidOperationException("Client allocated on Home.");
            var goal = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "Goal");
            goal.Text = "curl -X POST http://127.0.0.1/fixture -H 'X-Test: yes' -d data";
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "Continue  →")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (vm.SelectedTab?.MethodDisplay != "POST" || vm.SelectedTab.BodyContent != "data" ||
                vm.SelectedTab.LatestResponse != null) throw new InvalidOperationException("cURL import failed.");
            vm.OpenScratchTabCommand.Execute(null);
            vm.WorkbenchMode = WorkbenchMode.Request;
            var blank = vm.SelectedTab!;
            vm.OpenScratchTabCommand.Execute(null);
            var tab = vm.SelectedTab!;
            await Frame(window, timeout.Token);
            if (!window.GetVisualDescendants().OfType<TextBox>().Any(c => c.Name == "UrlEditor"))
                throw new InvalidOperationException("Client did not load.");
            ResponseSnapshot? baseline = null;
            foreach (var size in new[] { "small", "large" })
            {
                tab.Url = $"{origin}/{size}";
                for (var i = 0; i <= 5; i++)
                {
                    await Frame(window, timeout.Token);
                    var timer = Stopwatch.StartNew();
                    await tab.SendCommand.ExecuteAsync(null);
                    await Frame(window, timeout.Token);
                    var sendMs = timer.Elapsed.TotalMilliseconds;
                    if (tab.LatestResponse?.Status != 200) throw new InvalidOperationException("Loopback send failed");
                    if (baseline == null)
                    {
                        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent,
                            Key = Key.F, KeyModifiers = KeyModifiers.Control });
                        await Frame(window, timeout.Token);
                        var search = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ResponseFindText");
                        if (!search.IsEffectivelyVisible || tab.SelectedResponseTab != 1)
                            throw new InvalidOperationException("Response search unavailable");
                        search.Text = "text";
                        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
                        tab.SelectedResponseTab = 0;
                        var split = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "RequestResponseGrid");
                        if (split.RowDefinitions[1].ActualHeight <= 0 || split.RowDefinitions[3].ActualHeight <= 0)
                            throw new InvalidOperationException("Request or response hidden");
                        window.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "Insights")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Frame(window, timeout.Token);
                        var insights = desktop.Windows.Single(w => w.Title == "Response insights");
                        await Frame(insights, timeout.Token);
                        if (insights.GetVisualDescendants().OfType<ListBox>().Single().ItemCount == 0)
                            throw new InvalidOperationException("No response paths");
                        insights.Close();
                        Console.WriteLine("Lazy editor, response split and keyboard search passed.");
                    }
                    baseline ??= tab.LatestResponse;
                    vm.SelectedTab = blank;
                    await Frame(window, timeout.Token);
                    timer.Restart();
                    vm.SelectedTab = tab;
                    await Frame(window, timeout.Token);
                    var switchMs = timer.Elapsed.TotalMilliseconds;
                    if (i > 0) Console.WriteLine(JsonSerializer.Serialize(new { size, i, sendMs, switchMs }));
                }
            }
            if (ResponseComparer.Compare(baseline!, tab.LatestResponse!, new HashSet<string>(), []).Differences.Count == 0)
                throw new InvalidOperationException("Different responses compared equal.");
            using (var scope = App.Services.CreateScope())
            {
                var migration = scope.ServiceProvider.GetRequiredService<IPostmanMigration>();
                await migration.PreviewAsync(vm.WorkspaceId,
                    ["""{"info":{"name":"Probe"},"item":[{"request":{"method":"GET","url":"{{baseUrl}}/small"}}]}"""], timeout.Token);
                await migration.CommitAsync(timeout.Token);
                await vm.RefreshImportedAsync();
                if (!vm.CollectionTree.Any(c => c.Name == "Probe")) throw new InvalidOperationException("Import failed.");
            }
            await VerifyDraft(desktop, vm, origin, timeout.Token);
            desktop.Shutdown();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            desktop.Shutdown(1);
        }
    }

    private static async Task VerifyDraft(IClassicDesktopStyleApplicationLifetime desktop, MainViewModel vm,
        string origin, CancellationToken token)
    {
        var mediator = App.Services.GetRequiredService<IMediator>();
        var settingsVm = App.Services.GetRequiredService<SettingsViewModel>();
        await settingsVm.LoadAsync();
        settingsVm.ProfileName = "Local test";
        settingsVm.LlmBaseUrl = origin + "/v1";
        settingsVm.LlmModel = "fixture";
        settingsVm.LlmApiKey = "SYNTHETIC_PROFILE_SECRET";
        settingsVm.StoreProfileCommand.Execute(null);
        var profileFile = Path.Combine(Environment.GetEnvironmentVariable("TESTRA_DATA_HOME")!, "model-profiles-v1.protected");
        if ((await File.ReadAllTextAsync(profileFile, token)).Contains("SYNTHETIC_PROFILE_SECRET"))
            throw new InvalidOperationException("Unprotected key.");
        var restoredVm = App.Services.GetRequiredService<SettingsViewModel>();
        await restoredVm.LoadAsync();
        restoredVm.SelectedProfile = restoredVm.ProfilesList.Single();
        if (restoredVm.LlmApiKey != "SYNTHETIC_PROFILE_SECRET") throw new InvalidOperationException("Missing profile key.");
        restoredVm.UseOllamaCommand.Execute(null);
        if (restoredVm.LlmApiKey.Length != 0) throw new InvalidOperationException("Key carried across endpoints.");
        var streamed = await mediator.SendAsync(new TestLlmConnectionCommand(origin + "/stream", "fixture", "", true), token);
        if (!streamed.Succeeded) throw new InvalidOperationException(streamed.Error);
        var redirect = await mediator.SendAsync(new TestLlmConnectionCommand(origin + "/redirect", "fixture", ""), token);
        if (redirect.Succeeded || _modelCalls != 0) throw new InvalidOperationException("Model redirect followed.");
        var settings = await mediator.SendAsync(new SaveSettingsCommand("Dark", 30, true, 1048576,
            true, origin + "/v1", "fixture", ""), token);
        if (!settings.Succeeded) throw new InvalidOperationException(settings.Error);
        await vm.RefreshModelDraftDisclosureAsync();
        var shell = desktop.MainWindow!;
        vm.SelectedTab!.Url = origin + "/small";
        await vm.SelectedTab.SendCommand.ExecuteAsync(null);
        await Frame(shell, token);
        shell.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StudioButton")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Window? studio;
        while ((studio = desktop.Windows.FirstOrDefault(w => w.Title == "Test Studio")) == null)
            await Task.Delay(25, token);
        await Frame(studio, token);
        var timing = studio.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Content?.ToString()?.Contains("under 1 second") == true);
        timing.IsChecked = true;
        SavePreview(studio, "studio");
        Click(studio, "Open in Scenarios");
        Window? preview;
        while ((preview = desktop.Windows.FirstOrDefault(w => w.Title == "Review generated scenario")) == null)
            await Task.Delay(25, token);
        await Frame(preview, token);
        Click(preview, "Open draft");
        await Frame(shell, token);
        if (vm.Scenario.BuildPlan().Value?.Steps.Single().Assertions.Single().Kind != "durationUnder" || _approvedCalls != 0)
            throw new InvalidOperationException("Studio review failed");
        vm.Scenario.ClearCommand.Execute(null);
        Console.WriteLine("Studio selection and draft review passed.");
        vm.WorkbenchMode = WorkbenchMode.Scenario;
        vm.Scenario.Description = "GET {{baseUrl}}/small?key=SYNTHETIC_SECRET_ONLY";
        await Frame(desktop.MainWindow!, token);

        static void Click(Window window, string content)
        {
            var button = window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.IsVisible && b.Content?.ToString() == content);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        async Task Draft(string action)
        {
            Click(desktop.MainWindow!, "Draft");
            Window? review;
            while ((review = desktop.Windows.FirstOrDefault(w => w.Title == "Review AI draft")) == null)
                await Task.Delay(30, token);
            await Frame(review, token);
            Click(review, action);
            while (vm.Scenario.IsBusy) await Task.Delay(30, token);
            await Frame(desktop.MainWindow!, token);
        }

        await Draft("Cancel");
        if (_modelCalls != 0) throw new InvalidOperationException("Cancelled prompt was sent.");
        await Draft("Send to model");
        if (_modelCalls != 1 || _outbound == null || _outbound.Contains("SYNTHETIC_SECRET_ONLY")
            || !_outbound.Contains("[redacted]") || vm.Scenario.Steps.Count != 1)
            throw new InvalidOperationException($"Draft review failed: {vm.Scenario.Message}");
        var original = vm.Scenario.Steps.Single();
        await Draft("Send to model");
        if (_modelCalls != 2 || vm.Scenario.Steps.Single() != original)
            throw new InvalidOperationException("Invalid completion replaced an existing plan.");
        var plan = vm.Scenario.BuildPlan().Value!;
        var path = Path.Combine(Environment.GetEnvironmentVariable("TESTRA_DATA_HOME")!, "draft.testra.json");
        await File.WriteAllTextAsync(path, ScenarioFile.Write(plan), token);
        if (!ScenarioFile.Read(await File.ReadAllTextAsync(path, token)).Succeeded)
            throw new InvalidOperationException("Scenario failed to round-trip.");
        var restored = ScenarioFile.Read(await File.ReadAllTextAsync(path, token)).Value!;
        if (!restored.Steps.Single().RequiresApproval) throw new InvalidOperationException("Lost draft provenance.");
        vm.Scenario.LoadPlan(restored);
        foreach (var action in new[] { "Cancel", "Send request" })
        {
            Click(desktop.MainWindow!, "Run");
            Window? approval;
            while ((approval = desktop.Windows.FirstOrDefault(w => w.Title == "Confirm scenario destination")) == null)
            {
                if (!vm.Scenario.IsBusy) throw new InvalidOperationException($"Missing approval: {vm.Scenario.Message}");
                await Task.Delay(30, token);
            }
            await Frame(approval, token);
            if (_approvedCalls != 0) throw new InvalidOperationException("Premature execution.");
            Click(approval, action);
            while (vm.Scenario.IsBusy) await Task.Delay(30, token);
            await Frame(desktop.MainWindow!, token);
        }
        if (_approvedCalls != 1) throw new InvalidOperationException("Unexpected approved execution count.");
        vm.WorkbenchMode = WorkbenchMode.Request;
        vm.SelectedTab!.Url = origin + "/small";
        await vm.SelectedTab.SendCommand.ExecuteAsync(null);
        await Frame(desktop.MainWindow!, token);
        var main = desktop.MainWindow!;
        Click(main, "✦  Copilot");
        await Frame(main, token);
        var panel = main.GetVisualDescendants().OfType<Testra.App.Avalonia.Views.CopilotPanel>().Single();
        var copilot = (CopilotViewModel)panel.DataContext!;
        Click(main, "Explain this request");
        if (!copilot.Sources.Any(s => s.Included)) throw new InvalidOperationException("Context selection failed");
        var fields = new ContextChip(new EvidenceRef(3, "Response", "Status 200\n$.id (Number)\n$.name (String)"));
        fields.SelectedPaths = [fields.Paths[0]];
        if (fields.SelectedEvidence.Text != "Status 200\n$.id (Number)") throw new InvalidOperationException("Path selection leaked fields");
        var questionBox = panel.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "QuestionBox");
        questionBox.Focus();
        questionBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Enter, KeyModifiers = KeyModifiers.Control });
        Window? review;
        while ((review = desktop.Windows.FirstOrDefault(w => w.Title == "Review Copilot prompt")) == null)
        {
            if (!copilot.Busy) throw new InvalidOperationException("Copilot preview failed: " + copilot.Status);
            await Task.Delay(30, token);
        }
        await Frame(review, token);
        Click(review, "Send to model");
        while (copilot.Busy) await Task.Delay(30, token);
        if (copilot.Turns.Count != 1 || copilot.Turns[0].Sources.Length != 1)
            throw new InvalidOperationException("Missing evidence: " + copilot.Status);
        await Frame(main, token);
        CheckAlignment(main, expectFields: true);
        SavePreview(main, "copilot");
        var editTarget = vm.SelectedTab!;
        var cited = copilot.Turns.Single();
        if (cited.Target == null || !cited.Target.TryGetTarget(out var sourceTab) || sourceTab != editTarget)
            throw new InvalidOperationException("Wrong source tab");
        var oldName = editTarget.Name;
        var oldMethod = editTarget.Method;
        async Task Edit(string action, bool stale = false)
        {
            copilot.Intent = Testra.Application.Features.Scenarios.AssistantIntent.Edit;
            copilot.Question = "edit-fixture";
            copilot.Sources.First(s => s.Label == "Request").Included = true;
            Click(main, "Review  →");
            foreach (var title in new[] { "Review Copilot prompt", "Review request edits" })
            {
                Window? dialog;
                while ((dialog = desktop.Windows.FirstOrDefault(w => w.Title == title)) == null)
                    await Task.Delay(25, token);
                await Frame(dialog, token);
                if (title == "Review Copilot prompt") Click(dialog, "Send to model");
                else
                {
                    dialog.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Content?.ToString() == "method").IsChecked = false;
                    if (stale) editTarget.Name = "User edit";
                    Click(dialog, action);
                }
            }
            await Frame(main, token);
        }
        await Edit("Reject");
        if (editTarget.Name != oldName) throw new InvalidOperationException("Reject failed");
        await Edit("Apply selected");
        if (editTarget.Name != "Edited" || editTarget.Method != oldMethod) throw new InvalidOperationException("Partial edit failed");
        Click(main, "Undo");
        if (editTarget.Name != oldName) throw new InvalidOperationException("Undo failed");
        await Edit("Apply selected", true);
        if (editTarget.Name != "User edit") throw new InvalidOperationException("Lost concurrent edit");
        copilot.Refresh(true);
        await Edit("Open copy");
        if (editTarget == vm.SelectedTab || vm.SelectedTab!.RequestId != null || editTarget.Name != "User edit" || _approvedCalls != 1)
            throw new InvalidOperationException("Copy or execution isolation failed");
        Console.WriteLine("Partial apply, reject, undo, stale revision and copy passed.");
        main.Width = 930;
        await Task.Delay(150, token);
        await Frame(main, token);
        SavePreview(main, "compact");
        Testra.App.Avalonia.Services.ThemeService.Apply("Light");
        await Frame(main, token);
        CheckAlignment(main, expectFields: false);
        SavePreview(main, "light");
        SavePreview(panel, "light-panel-144dpi", 1.5);
        var store = new Testra.App.Avalonia.Services.ConversationStore(
            App.Services.GetRequiredService<Testra.Application.Abstractions.System.IAppDataPathProvider>(),
            App.Services.GetRequiredService<Testra.Application.Abstractions.Security.ISecretProtector>());
        if (store.Read(vm.WorkspaceId) != null) throw new InvalidOperationException("Unrequested storage");
        copilot.SetHistory(true);
        var count = copilot.Turns.Count;
        if (store.Read(vm.WorkspaceId)?.Length != count) throw new InvalidOperationException("History read failed");
        copilot.Delete(copilot.Turns[0]);
        if (store.Read(vm.WorkspaceId)?.Length != count - 1) throw new InvalidOperationException("Delete failed");
        copilot.Clear();
        if (store.Read(vm.WorkspaceId)?.Length != 0) throw new InvalidOperationException("Clear failed");
        copilot.SetHistory(false);
        if (store.Read(vm.WorkspaceId) != null) throw new InvalidOperationException("History disable failed");
        Console.WriteLine("Session-only default, protected persistence, delete, clear and opt-out passed.");
        Click(main, "✦  Copilot");
        main.Width = 1440;
        vm.WorkbenchMode = WorkbenchMode.Scenario;
        await Frame(main, token);
        var pending = await mediator.SendAsync(new SaveSettingsCommand("Dark", 30, true, 1048576,
            true, origin + "/pending", "fixture", "", LlmStreaming: true), token);
        if (!pending.Succeeded) throw new InvalidOperationException(pending.Error);
        vm.Scenario.Description = "GET /small";
        var prior = vm.Scenario.Steps.Single();
        var draft = Draft("Send to model");
        while (vm.Scenario.Message?.StartsWith("Receiving draft") != true)
        {
            if (draft.IsCompleted) throw new InvalidOperationException($"No stream progress: {vm.Scenario.Message}");
            await Task.Delay(30, token);
        }
        vm.SelectedTab = vm.OpenTabs.First();
        await draft.WaitAsync(TimeSpan.FromSeconds(4), token);
        if (vm.Scenario.Steps.Single() != prior) throw new InvalidOperationException("Stale stream replaced plan.");
        Console.WriteLine("Streaming cancellation on tab change passed.");
        vm.WorkbenchMode = WorkbenchMode.Scenario;
        var failedStep = vm.Scenario.BuildPlan().Value!.Steps.Single() with
        {
            Url = origin + "/correct", Method = Testra.Domain.Enums.HttpMethodType.Post,
            Body = "invalid", Assertions = [new("status", "201", null, null)]
        };
        vm.Scenario.LoadPlan(new([failedStep]));
        _historical = true;
        await vm.Scenario.RunAsync(vm.WorkspaceId, null, (_, _) => Task.FromResult(true));
        _historical = false;
        await Frame(main, token);
        var passing = vm.Scenario.LastRun!;
        if (!passing.Passed) throw new InvalidOperationException("No passing baseline");
        Click(main, "Baseline");
        Click(await Dialog("Scenario baseline"), "Pin passing run");
        await Frame(main, token);
        var disk = new Testra.App.Avalonia.Services.ScenarioBaselines(
            App.Services.GetRequiredService<Testra.Application.Abstractions.System.IAppDataPathProvider>(),
            App.Services.GetRequiredService<Testra.Application.Abstractions.Security.ISecretProtector>());
        if (disk.Pinned(passing)?.Id != passing.Id) throw new InvalidOperationException("Baseline was not saved");
        await vm.Scenario.RunAsync(vm.WorkspaceId, null, (_, _) => Task.FromResult(true));
        await Frame(main, token);
        var failed = vm.Scenario.Results.Single();
        if (failed.Passed || _approvedCalls != 2) throw new InvalidOperationException("Missing failure");
        Click(main, "Explain failure");
        async Task<Window> Dialog(string title)
        {
            Window? target;
            while ((target = desktop.Windows.FirstOrDefault(w => w.Title == title)) == null)
                await Task.Delay(25, token);
            await Frame(target, token);
            return target;
        }
        var diagnosis = await Dialog("Explain failure");
        var facts = string.Join("\n", diagnosis.GetVisualDescendants().OfType<SelectableTextBlock>().Select(b => b.Text));
        if (!facts.Contains("Pinned run") || !facts.Contains("201 → 422") || !facts.Contains("check 1 passed → failed"))
            throw new InvalidOperationException("Missing historical comparison: " + facts);
        SavePreview(diagnosis, "diagnosis");
        Click(diagnosis, "Ask Copilot");
        await Frame(main, token);
        if (!copilot.Sources.Any(c => c.Included && c.Label == "Failure") ||
            !copilot.Sources.Any(c => c.Included && c.Label == "Baseline" && c.Evidence.Text.Contains("201 → 422")) ||
            copilot.Question.Contains("422") || copilot.Sources.Any(c => c.Included && c.Evidence.Text.Contains("invalid")))
            throw new InvalidOperationException("Incorrect historical evidence selection");
        Click(main, "✦  Copilot");
        Click(main, "Explain failure");
        diagnosis = await Dialog("Explain failure");
        diagnosis.GetVisualDescendants().OfType<TextBox>().Single().Text = "valid";
        Click(diagnosis, "Review retry");
        Click(await Dialog("Review retry"), "Continue to approvals");
        var retryApproval = await Dialog("Confirm scenario destination");
        if (_approvedCalls != 2) throw new InvalidOperationException("Retry skipped approval");
        Click(retryApproval, "Send request");
        var compared = await Dialog("Compare retry");
        if (!compared.GetVisualDescendants().OfType<SelectableTextBlock>().Any(b => b.Text?.Contains("201") == true && b.Text.Contains("Pass")))
            throw new InvalidOperationException("Correction did not pass");
        compared.Close();
        if (_approvedCalls != 3 || vm.Scenario.Results.Single() != failed)
            throw new InvalidOperationException("Retry replaced original evidence");
        if (disk.Pinned(passing)?.Id != passing.Id) throw new InvalidOperationException("Retry changed baseline");
        Click(main, "Baseline");
        Click(await Dialog("Scenario baseline"), "Remove pin");
        await Frame(main, token);
        if (disk.Pinned(passing) != null) throw new InvalidOperationException("Pin persisted");
        var session = App.Services.GetRequiredService<Testra.App.Avalonia.Services.ScenarioBaselines>();
        if (!session.Compare(vm.Scenario.LastRun!, 0).Contains("Previous passing run"))
            throw new InvalidOperationException("Missing session comparison");
        Console.WriteLine("Baseline pin, reopen, comparison, retry isolation and removal passed.");
        Console.WriteLine("Failure review and approved isolated retry passed.");
        if (Environment.GetEnvironmentVariable("TESTRA_PROBE_CLI") is { } executable)
        {
            var cliHome = Directory.CreateTempSubdirectory("testra-offline-").FullName;
            var request = failedStep with { Body = "valid", Assertions = [], ResponseContracts = null };
            var candidate = TestDesigner.Generate(request, new ResponseSnapshot(201, "{}", false, []))
                .Single(item => item.Group == "Happy path");
            var files = StudioSuite.Build([candidate]);
            foreach (var file in files) await File.WriteAllTextAsync(Path.Combine(cliHome, file.Key), file.Value, token);
            var entry = SuiteFile.Read(files["suite.json"]).Value!.Single();
            var reopened = StudioSuite.Reopen(files["suite.json"], entry.Path, files[entry.Path]);
            vm.Scenario.LoadPlan(reopened);
            var calls = _modelCalls;
            await vm.Scenario.RunAsync(vm.WorkspaceId, null, (_, _) => Task.FromResult(true));
            await Frame(main, token);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
                WorkingDirectory = cliHome, ArgumentList = { "run-suite", "suite.json", "--approve-origin", origin, "--junit", "results.xml" } };
            start.Environment["TESTRA_DATA_HOME"] = cliHome;
            using var cli = Process.Start(start)!;
            await cli.WaitForExitAsync(token);
            if (cli.ExitCode != 0 || !vm.Scenario.Results.Single().Passed || calls != _modelCalls ||
                !File.Exists(Path.Combine(cliHome, "results.xml"))) throw new InvalidOperationException("Offline suite mismatch");
            var wrong = candidate with { Plan = new([candidate.Plan.Steps.Single() with { Body = "invalid" }]) };
            foreach (var file in StudioSuite.Build([wrong]))
                await File.WriteAllTextAsync(Path.Combine(cliHome, file.Key), file.Value, token);
            using var negative = Process.Start(start)!;
            await negative.WaitForExitAsync(token);
            if (negative.ExitCode != 1 || _modelCalls != calls) throw new InvalidOperationException("Wrong response passed");
            Console.WriteLine("Studio suite desktop and CLI parity passed with a fresh CLI workspace and no model calls.");
        }
        Console.WriteLine("Draft review, cancellation, masking, recovery and scenario round-trip passed.");
    }

    private static void CheckAlignment(Window window, bool expectFields)
    {
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToArray();
        var rail = buttons.Where(b => b.Classes.Contains("mode")).ToArray();
        var studio = rail.Single(b => b.Name == "StudioButton");
        if (rail.Any(b => b.Bounds.Size != studio.Bounds.Size) || studio.Bounds.Width > 69)
            throw new InvalidOperationException("Navigation buttons no longer fit the same rail slot.");

        var chips = buttons.Where(b => b.Classes.Contains("contextChip")).ToArray();
        if (chips.Length < 2 || (expectFields && !chips.Any(b => b.Content?.ToString() == "Fields…")))
            throw new InvalidOperationException("Missing context actions.");
        foreach (var chip in chips)
        {
            var label = chip.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible);
            var center = label.TranslatePoint(new Point(label.Bounds.Width / 2, label.Bounds.Height / 2), chip);
            // Allow a logical pixel for fractional display scaling and layout rounding.
            if (center == null || Math.Abs(center.Value.X - chip.Bounds.Width / 2) > 1 ||
                Math.Abs(center.Value.Y - chip.Bounds.Height / 2) > 1 ||
                Math.Abs(chip.Bounds.Height - chips[0].Bounds.Height) > 1 ||
                (chip.Content is TextBlock && label.Bounds.Height > 16))
                throw new InvalidOperationException("Misaligned context label: " + label.Text);
        }
    }

    private static void SavePreview(Visual visual, string name, double scale = 1)
    {
        if (Environment.GetEnvironmentVariable("TESTRA_PROBE_IMAGES") is not { } folder) return;
        Directory.CreateDirectory(folder);
        var size = visual.Bounds.Size;
        using var bitmap = new global::Avalonia.Media.Imaging.RenderTargetBitmap(
            new PixelSize((int)(size.Width * scale), (int)(size.Height * scale)), new Vector(96 * scale, 96 * scale));
        bitmap.Render(visual);
        bitmap.Save(Path.Combine(folder, name + ".png"), new global::Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    // Wait through one render opportunity. This measures UI latency, not physical display time.
    private static Task Frame(Window window, CancellationToken token)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.RequestAnimationFrame(_ => window.RequestAnimationFrame(_ => done.SetResult()));
        return done.Task.WaitAsync(token);
    }
}
