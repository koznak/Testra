using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.App.Avalonia.Services;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;
using Testra.Application.Features.Environments;
using Testra.Application.Features.History;
using Testra.Application.Features.ImportExport;
using Testra.Application.Features.Settings;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.App.Avalonia.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IMediator _mediator;
    private readonly WorkbenchSessionStore _session;
    private readonly HashSet<RequestTabViewModel> _loadingSessionTabs = [];
    private bool _rebuildingCollectionTree;
    private const int HistoryPageSize = 100;
    private int _historyOffset;
    private int _historyLoadGeneration;
    [ObservableProperty] private bool _hasOlderHistory;
    [ObservableProperty] private bool _hasNewerHistory;

    public MainViewModel(IMediator mediator, IUiDispatcher ui, WorkbenchSessionStore session, ScenarioBaselines baselines)
    {
        _mediator = mediator;
        _session = session;

        // The empty states are driven by "does this list have anything in it", which is a
        // computed property over a collection. Without these hooks the flag only refreshes when
        // a command happens to raise it by hand, so a caller that mutates the collection directly
        // leaves the tree hidden behind an empty state that says there is nothing to show.
        CollectionTree.CollectionChanged += (_, _) =>
        {
            if (!_rebuildingCollectionTree)
            {
                UpdateVisibleCollectionNodes();
            }
        };
        HistoryItems.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasHistory));
        Scenario = new ScenarioViewModel(mediator, ui, baselines);
        Scenario.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(ScenarioViewModel.HasPlan) or nameof(ScenarioViewModel.IsBusy))
            {
                RunScenarioCommand.NotifyCanExecuteChanged();
                DraftScenarioCommand.NotifyCanExecuteChanged();
            }
        };
    }

    public ScenarioViewModel Scenario { get; }

    public ObservableCollection<TreeNodeViewModel> CollectionTree { get; } = [];
    [ObservableProperty] private IReadOnlyList<TreeNodeViewModel> _visibleCollectionNodes = [];

    public ObservableCollection<RequestTabViewModel> OpenTabs { get; } = [];
    public ObservableCollection<EnvironmentDto> Environments { get; } = [];
    public ObservableCollection<HistoryItemDto> HistoryItems { get; } = [];

    [ObservableProperty] private Guid _workspaceId;
    [ObservableProperty] private RequestTabViewModel? _selectedTab;
    [ObservableProperty] private TreeNodeViewModel? _selectedNode;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScenarioEnvironmentLabel))]
    private EnvironmentDto? _selectedEnvironment;
    [ObservableProperty] private string _modelDraftDisclosure = "Configure an AI model in Settings to draft a scenario.";
    [ObservableProperty] private string _statusMessage = "Welcome to Testra";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isHistoryOpen;
    [ObservableProperty] private WorkbenchMode _workbenchMode = WorkbenchMode.Scenario;
    [ObservableProperty] private double _sidebarWidth = 280;
    [ObservableProperty] private double _responseHeight = 280;

    public bool HasCollections => CollectionTree.Count > 0;

    public bool HasHistory => HistoryItems.Count > 0;

    private bool _resume;
    public bool IsHome => WorkbenchMode == WorkbenchMode.Home;
    [ObservableProperty] private bool _modelReady;
    [ObservableProperty] private string _modelLabel = "Configure model";

    public bool IsScenarioMode => WorkbenchMode == WorkbenchMode.Scenario;

    public string ScenarioEnvironmentLabel => $"Environment: {SelectedEnvironment?.Name ?? "None"}";

    public bool IsRequestMode => WorkbenchMode == WorkbenchMode.Request;

    public async Task ImportOpenApiAsync(Testra.Application.Abstractions.ImportExport.OpenApiImport document,
        IReadOnlySet<Guid> selected, string? oauthProfile)
    {
        var result = await _mediator.SendAsync(new Testra.Application.Features.ImportExport.ImportOpenApiCommand(
            WorkspaceId, document, selected, oauthProfile));
        StatusMessage = result.Succeeded ? $"Imported {document.Title}." : result.Error ?? "OpenAPI import failed.";
        if (result.Succeeded) await RefreshCollectionsAsync();
    }

    public async Task InitializeAsync(Guid initialWorkspace = default)
    {
        IsBusy = true;
        try
        {
            var workspace = initialWorkspace == Guid.Empty
                ? await _mediator.SendAsync(new GetWorkspaceIdQuery())
                : Testra.Application.Common.Result.Success(initialWorkspace);
            if (!workspace.Succeeded || workspace.Value == Guid.Empty)
            {
                StatusMessage = workspace.Error ?? "Failed to load workspace.";
                return;
            }

            WorkspaceId = workspace.Value;
            var settings = await _mediator.SendAsync(new GetSettingsQuery());
            SetModelDraftDisclosure(settings.Value);
            _resume = settings.Value?.StartupView == "Resume";
            WorkbenchMode = settings.Value?.StartupView switch
            {
                "Request" => WorkbenchMode.Request,
                "Scenario" => WorkbenchMode.Scenario,
                _ => WorkbenchMode.Home
            };
            StartupTrace.Mark("workspace-settings-ready");
            await RefreshCollectionsAsync();
            StartupTrace.Mark("collections-ready");
            await RefreshEnvironmentsAsync();
            StartupTrace.Mark("environments-ready");
            await RestoreSessionAsync();
            StartupTrace.Mark("session-ready");

            if (OpenTabs.Count == 0)
            {
                OpenScratchTab();
            }

            if (IsHistoryOpen)
            {
                await RefreshHistoryAsync();
            }

            StatusMessage = "Ready";
        }
        finally
        {
            IsBusy = false;
            if (IsRequestMode && SelectedTab is { IsDeferred: true } pending)
            {
                _ = LoadSessionTabAsync(pending);
            }
        }
    }

    public void SaveSession()
    {
        if (WorkspaceId == Guid.Empty || IsBusy)
        {
            return;
        }

        _session.Write(new WorkbenchSession(
            WorkspaceId,
            SelectedTab is { } selected ? OpenTabs.IndexOf(selected) : -1,
            OpenTabs.Select(tab => tab.CaptureSessionTab()).ToArray(),
            Scenario.Description,
            Scenario.Steps.Select(step => new ScenarioSessionStep(
                step.Name, step.Method, step.Url, step.QueryText, step.HeaderText, step.Body,
                step.AssertionText, step.CaptureText, step.IsExpanded, step.OauthProfile, step.ResponseContracts, step.RequiresApproval)).ToArray(), WorkbenchMode.ToString()));
    }

    private async Task RestoreSessionAsync()
    {
        if (_session.Read() is not { } session || session.WorkspaceId != WorkspaceId)
        {
            return;
        }

        if (_resume && Enum.TryParse<WorkbenchMode>(session.LastView, out var last) && Enum.IsDefined(last))
            WorkbenchMode = last;

        for (var index = 0; index < session.Tabs.Count; index++)
        {
            var saved = session.Tabs[index];
            var node = saved.RequestId is Guid id ? FindNode(CollectionTree, id) : null;
            if (saved.Draft is null && node is null)
            {
                continue;
            }

            var tab = CreateTab();
            if (saved.Draft is { } draft)
            {
                tab.RestoreSessionDraft(node is null ? saved with { RequestId = null } : saved, draft);
            }
            else
            {
                tab.DeferSessionTab(node!, saved.EditorTab);
            }

            OpenTabs.Add(tab);
            if (index == session.SelectedTab)
            {
                SelectedTab = tab;
            }
        }

        SelectedTab ??= OpenTabs.FirstOrDefault();
        if (IsRequestMode && SelectedTab is { } selected)
        {
            await LoadSessionTabAsync(selected);
        }
        Scenario.Description = session.ScenarioDescription;
        foreach (var step in session.ScenarioSteps)
        {
            Scenario.Steps.Add(new ScenarioStepViewModel
            {
                Name = step.Name, Method = step.Method, Url = step.Url, QueryText = step.Query,
                HeaderText = step.Headers, Body = step.Body, AssertionText = step.Assertions,
                CaptureText = step.Captures, IsExpanded = step.IsExpanded, OauthProfile = step.OAuthProfile,
                RequiresApproval = step.RequiresApproval,
                ResponseContracts = step.ResponseContracts
            });
        }
    }

    public async Task RefreshModelDraftDisclosureAsync()
    {
        var result = await _mediator.SendAsync(new GetSettingsQuery());
        SetModelDraftDisclosure(result.Value);
    }

    private void SetModelDraftDisclosure(AppSettingsDto? settings)
    {
        if (settings is { LlmModel.Length: > 0 } &&
            Uri.TryCreate(settings.LlmBaseUrl, UriKind.Absolute, out var endpoint))
        {
            var destination = endpoint.IsDefaultPort ? endpoint.IdnHost : $"{endpoint.IdnHost}:{endpoint.Port}";
            ModelReady = true;
            ModelLabel = settings.LlmModel;
            ModelDraftDisclosure = $"Review the prompt before sharing with {destination}.";
            return;
        }

        ModelReady = false;
        ModelLabel = "Configure model";
        ModelDraftDisclosure = "Configure an AI model in Settings to draft a scenario.";
    }

    [RelayCommand]
    private async Task RefreshCollectionsAsync()
    {
        var result = await _mediator.SendAsync(new GetCollectionsQuery(WorkspaceId));
        if (!result.Succeeded || result.Value is null)
        {
            StatusMessage = result.Error ?? "Failed to load collections.";
            return;
        }

        // The tree is rebuilt from scratch, so remember which nodes were open and put them back.
        // Without this every refresh collapsed the collections the user had expanded.
        var existing = new HashSet<Guid>();
        CollectNodeIds(CollectionTree, existing);
        var expanded = new HashSet<Guid>();
        CollectExpanded(CollectionTree, expanded);
        var selectedId = SelectedNode?.Id;

        _rebuildingCollectionTree = true;
        try
        {
            CollectionTree.Clear();
            foreach (var collection in result.Value)
            {
                CollectionTree.Add(MapCollection(collection));
            }

            RestoreExpanded(CollectionTree, existing, expanded);
        }
        finally
        {
            _rebuildingCollectionTree = false;
        }

        UpdateVisibleCollectionNodes(selectedId);
    }

    public void SetCollectionExpanded(TreeNodeViewModel node, bool expanded)
    {
        if (!node.HasChildren || node.IsExpanded == expanded)
        {
            return;
        }

        node.IsExpanded = expanded;
        UpdateVisibleCollectionNodes(node.Id);
    }

    private void UpdateVisibleCollectionNodes(Guid? selectedId = null)
    {
        selectedId ??= SelectedNode?.Id;
        var rows = new List<TreeNodeViewModel>();
        AddVisibleRows(CollectionTree, rows, depth: 0, parent: null);
        VisibleCollectionNodes = rows;
        SelectedNode = selectedId is Guid id ? rows.FirstOrDefault(row => row.Id == id) : null;
        OnPropertyChanged(nameof(HasCollections));
    }

    private static void AddVisibleRows(IEnumerable<TreeNodeViewModel> nodes, List<TreeNodeViewModel> rows,
        int depth, TreeNodeViewModel? parent)
    {
        foreach (var node in nodes)
        {
            node.VisibleParent = parent;
            node.RowIndent = new global::Avalonia.Thickness(depth * 16, 0, 0, 0);
            rows.Add(node);
            if (node.IsExpanded)
            {
                AddVisibleRows(node.Children, rows, depth + 1, node);
            }
        }
    }

    private static void CollectNodeIds(IEnumerable<TreeNodeViewModel> nodes, HashSet<Guid> target)
    {
        foreach (var node in nodes)
        {
            target.Add(node.Id);
            CollectNodeIds(node.Children, target);
        }
    }

    private static void CollectExpanded(IEnumerable<TreeNodeViewModel> nodes, HashSet<Guid> target)
    {
        foreach (var node in nodes)
        {
            if (node.Children.Count == 0)
            {
                continue;
            }

            if (node.IsExpanded)
            {
                target.Add(node.Id);
            }

            CollectExpanded(node.Children, target);
        }
    }

    private static void RestoreExpanded(
        IEnumerable<TreeNodeViewModel> nodes,
        HashSet<Guid> existing,
        HashSet<Guid> expanded)
    {
        foreach (var node in nodes)
        {
            // Only nodes that were observed before the refresh are restored, and only nodes that
            // can actually expand. Anything the refresh introduced keeps its default state.
            if (existing.Contains(node.Id) && node.Children.Count > 0)
            {
                node.IsExpanded = expanded.Contains(node.Id);
            }

            RestoreExpanded(node.Children, existing, expanded);
        }
    }

    [RelayCommand]
    private async Task RefreshEnvironmentsAsync()
    {
        var result = await _mediator.SendAsync(new GetEnvironmentsQuery(WorkspaceId));
        if (!result.Succeeded || result.Value is null)
        {
            return;
        }

        var active = await _mediator.SendAsync(new GetActiveEnvironmentIdQuery());
        Environments.Clear();
        foreach (var env in result.Value)
        {
            Environments.Add(env);
        }

        SelectedEnvironment = Environments.FirstOrDefault(e => e.Id == active.Value);
    }

    [RelayCommand]
    private Task RefreshHistoryAsync() => LoadHistoryPageAsync(0);

    [RelayCommand]
    private Task OlderHistoryAsync() => LoadHistoryPageAsync(_historyOffset + HistoryPageSize);

    [RelayCommand]
    private Task NewerHistoryAsync() => LoadHistoryPageAsync(Math.Max(0, _historyOffset - HistoryPageSize));

    private async Task LoadHistoryPageAsync(int offset)
    {
        if (!IsHistoryOpen || WorkspaceId == Guid.Empty)
        {
            return;
        }

        var generation = ++_historyLoadGeneration;
        var result = await _mediator.SendAsync(new GetHistoryQuery(WorkspaceId, HistoryPageSize + 1, offset));
        if (generation != _historyLoadGeneration || !IsHistoryOpen || !result.Succeeded || result.Value is null)
        {
            return;
        }

        _historyOffset = offset;
        HasOlderHistory = result.Value.Count > HistoryPageSize;
        HasNewerHistory = offset > 0;
        HistoryItems.Clear();
        foreach (var item in result.Value.Take(HistoryPageSize))
        {
            HistoryItems.Add(item);
        }
    }

    [RelayCommand]
    private async Task CreateCollectionAsync()
    {
        var result = await _mediator.SendAsync(new CreateCollectionCommand(WorkspaceId, $"Collection {CollectionTree.Count + 1}"));
        if (result.Succeeded)
        {
            await RefreshCollectionsAsync();
            StatusMessage = "Collection created";
        }
    }

    [RelayCommand]
    private async Task CreateFolderAsync(TreeNodeViewModel? node)
    {
        var collectionId = ResolveCollectionId(node);
        if (collectionId is null)
        {
            StatusMessage = "Select a collection first.";
            return;
        }

        Guid? parentFolderId = node?.Kind == TreeNodeKind.Folder ? node.Id : null;
        var result = await _mediator.SendAsync(new CreateFolderCommand(collectionId.Value, "New Folder", parentFolderId));
        if (result.Succeeded)
        {
            await RefreshCollectionsAsync();
        }
    }

    [RelayCommand]
    private async Task CreateRequestAsync(TreeNodeViewModel? node)
    {
        var collectionId = ResolveCollectionId(node);
        if (collectionId is null)
        {
            // Create a collection then a request.
            var collection = await _mediator.SendAsync(new CreateCollectionCommand(WorkspaceId, "My Collection"));
            if (!collection.Succeeded || collection.Value is null)
            {
                StatusMessage = collection.Error ?? "Could not create collection.";
                return;
            }

            collectionId = collection.Value.Id;
            await RefreshCollectionsAsync();
        }

        Guid? folderId = node?.Kind == TreeNodeKind.Folder ? node.Id : null;
        var created = await _mediator.SendAsync(new CreateRequestCommand(collectionId.Value, folderId, "New Request"));
        if (!created.Succeeded || created.Value is null)
        {
            StatusMessage = created.Error ?? "Could not create request.";
            return;
        }

        await RefreshCollectionsAsync();

        // The tree is rebuilt after the refresh, so the node instance is new. Select it so the
        // new request is visibly part of its collection instead of leaving the tree collapsed.
        var createdNode = FindNode(CollectionTree, created.Value.Id);
        if (createdNode is not null)
        {
            SelectedNode = createdNode;
        }

        await OpenRequestAsync(created.Value.Id);
    }

    private static TreeNodeViewModel? FindNode(IEnumerable<TreeNodeViewModel> nodes, Guid id)
    {
        foreach (var node in nodes)
        {
            if (node.Id == id)
            {
                return node;
            }

            var match = FindNode(node.Children, id);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    [RelayCommand]
    private async Task DeleteNodeAsync(TreeNodeViewModel? node)
    {
        if (node is null)
        {
            return;
        }

        var result = node.Kind switch
        {
            TreeNodeKind.Collection => await _mediator.SendAsync(new DeleteCollectionCommand(node.Id)),
            TreeNodeKind.Folder => await _mediator.SendAsync(new DeleteFolderCommand(node.Id)),
            TreeNodeKind.Request => await _mediator.SendAsync(new DeleteRequestCommand(node.Id)),
            _ => Testra.Application.Common.Result.Failure("Unknown node.")
        };

        if (result.Succeeded)
        {
            await RefreshCollectionsAsync();
            StatusMessage = "Deleted";
        }
        else
        {
            StatusMessage = result.Error ?? "Delete failed.";
        }
    }

    [RelayCommand]
    private async Task RenameNodeAsync((TreeNodeViewModel Node, string Name) args)
    {
        var result = args.Node.Kind switch
        {
            TreeNodeKind.Collection => await _mediator.SendAsync(new RenameCollectionCommand(args.Node.Id, args.Name)),
            TreeNodeKind.Folder => await _mediator.SendAsync(new RenameFolderCommand(args.Node.Id, args.Name)),
            TreeNodeKind.Request => await _mediator.SendAsync(new RenameRequestCommand(args.Node.Id, args.Name)),
            _ => Testra.Application.Common.Result.Failure("Unknown node.")
        };

        if (result.Succeeded)
        {
            args.Node.Name = args.Name;
            if (args.Node.Kind == TreeNodeKind.Request)
            {
                var tab = OpenTabs.FirstOrDefault(t => t.RequestId == args.Node.Id);
                if (tab is not null)
                {
                    tab.Name = args.Name;
                }
            }
        }
    }

    [RelayCommand]
    private void OpenScratchTab()
    {
        var tab = CreateTab();
        tab.LoadScratch();
        OpenTabs.Add(tab);
        SelectedTab = tab;
    }

    [RelayCommand]
    private async Task OpenRequestAsync(Guid requestId)
    {
        ShowRequest();
        var existing = OpenTabs.FirstOrDefault(t => t.RequestId == requestId);
        if (existing is not null)
        {
            SelectedTab = existing;
            return;
        }

        var detail = await _mediator.SendAsync(new GetRequestQuery(requestId));
        if (!detail.Succeeded || detail.Value is null)
        {
            StatusMessage = detail.Error ?? "Request not found.";
            return;
        }

        var tab = CreateTab();
        tab.LoadFromDetail(detail.Value);
        OpenTabs.Add(tab);
        SelectedTab = tab;
    }

    [RelayCommand]
    private void CloseTab(RequestTabViewModel? tab)
    {
        if (tab is null)
        {
            return;
        }

        var index = OpenTabs.IndexOf(tab);
        OpenTabs.Remove(tab);
        tab.Sent -= OnTabSent;
        tab.CancelSendCommand.Execute(null);
        if (SelectedTab == tab)
        {
            SelectedTab = OpenTabs.ElementAtOrDefault(Math.Max(0, index - 1))
                          ?? OpenTabs.FirstOrDefault();
        }

        if (OpenTabs.Count == 0)
        {
            OpenScratchTab();
        }
    }

    [RelayCommand]
    private async Task SelectedEnvironmentChangedAsync()
    {
        await _mediator.SendAsync(new SetActiveEnvironmentCommand(WorkspaceId, SelectedEnvironment?.Id));
    }

    [RelayCommand]
    private async Task CreateEnvironmentAsync()
    {
        var result = await _mediator.SendAsync(new CreateEnvironmentCommand(WorkspaceId, $"Environment {Environments.Count + 1}"));
        if (result.Succeeded)
        {
            await RefreshEnvironmentsAsync();
            SelectedEnvironment = Environments.LastOrDefault();
            await SelectedEnvironmentChangedAsync();
        }
    }

    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        await _mediator.SendAsync(new ClearHistoryCommand(WorkspaceId));
        await RefreshHistoryAsync();
    }

    [RelayCommand]
    private async Task ReopenHistoryAsync(HistoryItemDto? item)
    {
        if (item is null)
        {
            return;
        }

        // One tab per history entry. Re-clicking the same row repeatedly used to stack identical
        // tabs; bringing the existing one forward is what a history list should do. The drawer
        // stays open so the list remains browsable after each pick.
        ShowRequest();
        var existing = OpenTabs.FirstOrDefault(t => t.HistoryId == item.Id);
        if (existing is not null)
        {
            SelectedTab = existing;
            return;
        }

        try
        {
            if (string.IsNullOrEmpty(item.RequestSnapshotJson))
            {
                var detail = await _mediator.SendAsync(new GetHistoryItemQuery(item.Id));
                if (!detail.Succeeded || detail.Value is not { } fetched)
                {
                    StatusMessage = detail.Error ?? "History item not found.";
                    return;
                }

                item = fetched;
                // Selection and pointer handlers can request the same detail concurrently.
                var alreadyOpened = OpenTabs.FirstOrDefault(tab => tab.HistoryId == item.Id);
                if (alreadyOpened is not null)
                {
                    SelectedTab = alreadyOpened;
                    return;
                }
            }

            using var doc = JsonDocument.Parse(item.RequestSnapshotJson);
            var root = doc.RootElement;
            var tab = CreateTab();
            tab.LoadScratch();
            tab.Name = item.RequestName;
            tab.Method = item.Method;
            tab.Url = root.TryGetProperty("Url", out var urlProp) ? urlProp.GetString() ?? item.Url : item.Url;

            if (root.TryGetProperty("QueryParams", out var query))
            {
                ApplyKeyValues(tab.QueryParams, query);
            }

            if (root.TryGetProperty("Headers", out var headers))
            {
                ApplyKeyValues(tab.Headers, headers);
            }

            if (root.TryGetProperty("Body", out var body))
            {
                if (body.TryGetProperty("Mode", out var mode) && Enum.TryParse<BodyMode>(mode.ToString(), true, out var bodyMode))
                {
                    tab.BodyMode = bodyMode;
                }

                if (body.TryGetProperty("RawContent", out var raw))
                {
                    tab.BodyContent = raw.GetString() ?? string.Empty;
                }
            }

            if (root.TryGetProperty("Auth", out var auth))
            {
                if (auth.TryGetProperty("Type", out var type) && Enum.TryParse<AuthType>(type.ToString(), true, out var authType))
                {
                    tab.AuthType = authType;
                }

                if (auth.TryGetProperty("BearerToken", out var token))
                {
                    tab.BearerToken = token.GetString() ?? string.Empty;
                }
            }

            tab.HistoryId = item.Id;
            OpenTabs.Add(tab);
            SelectedTab = tab;
        }
        catch
        {
            StatusMessage = "Could not reopen history item.";
        }
    }

    public async Task RefreshImportedAsync()
    {
        await RefreshCollectionsAsync();
        await RefreshEnvironmentsAsync();
        StatusMessage = "Postman import complete";
    }

    public async Task<string?> ExportCollectionJsonAsync(Guid collectionId)
    {
        var result = await _mediator.SendAsync(new ExportPostmanCollectionCommand(collectionId));
        if (!result.Succeeded)
        {
            StatusMessage = result.Error ?? "Export failed.";
            return null;
        }

        StatusMessage = "Collection exported";
        return result.Value;
    }

    [RelayCommand]
    private async Task SaveSelectedTabAsync()
    {
        if (SelectedTab is null || SelectedTab.IsDeferred)
        {
            return;
        }

        if (SelectedTab.CollectionId is null)
        {
            // Reuse the collection this tab created earlier instead of adding another one on
            // every save of the same scratch tab.
            if (SelectedTab.PendingCollectionId is null)
            {
                var collection = await _mediator.SendAsync(new CreateCollectionCommand(WorkspaceId, "My Collection"));
                if (collection.Succeeded && collection.Value is not null)
                {
                    SelectedTab.PendingCollectionId = collection.Value.Id;
                }
            }

            if (SelectedTab.PendingCollectionId is not null)
            {
                SelectedTab.CollectionId = SelectedTab.PendingCollectionId;
            }
        }

        await SelectedTab.SaveCommand.ExecuteAsync(null);
        await RefreshCollectionsAsync();
        await RefreshHistoryAsync();
    }

    [RelayCommand]
    private async Task SendSelectedTabAsync()
    {
        if (!IsRequestMode || SelectedTab is null || SelectedTab.IsDeferred)
        {
            return;
        }

        await SelectedTab.SendCommand.ExecuteAsync(null);
        // Sending from a collection request also updates the request's history link, so the
        // tree can change. A single query keeps both panels truthful.
        await RefreshCollectionsAsync();
    }

    [RelayCommand]
    private void ToggleHistory()
    {
        IsHistoryOpen = !IsHistoryOpen;
    }

    [RelayCommand]
    private void ShowScenario() => WorkbenchMode = WorkbenchMode.Scenario;

    [RelayCommand]
    private void ShowRequest() => WorkbenchMode = WorkbenchMode.Request;

    partial void OnWorkbenchModeChanged(WorkbenchMode value)
    {
        OnPropertyChanged(nameof(IsHome));
        OnPropertyChanged(nameof(IsScenarioMode));
        OnPropertyChanged(nameof(IsRequestMode));
        if (IsRequestMode && !IsBusy && SelectedTab is { } selected)
        {
            _ = LoadSessionTabAsync(selected);
        }
    }

    [RelayCommand]
    private void AddRequestToScenario() => AddRequestToScenario(null);

    public void AddRequestToScenario(ScenarioAssertion? additionalAssertion)
    {
        if (SelectedTab is not { IsDeferred: false } tab || Scenario.IsBusy)
        {
            return;
        }

        if (Scenario.Steps.Count >= ScenarioPlanParser.MaxSteps)
        {
            StatusMessage = $"A scenario can contain up to {ScenarioPlanParser.MaxSteps} steps.";
            return;
        }

        if (tab.AuthType != AuthType.None || tab.BodyMode == BodyMode.FormUrlEncoded)
        {
            StatusMessage = "Use explicit headers and a text body to add this request to a scenario.";
            return;
        }

        var step = CreateScenarioRequest(tab, additionalAssertion);
        AppendScenarioStep(step);
    }

    internal static ScenarioStep CreateScenarioRequest(RequestTabViewModel tab, ScenarioAssertion? additionalAssertion = null)
    {
        var headers = ToScenarioPairs(tab.Headers);
        if (tab.BodyMode is BodyMode.Json or BodyMode.Xml &&
            !headers.Any(header => header.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)))
        {
            headers.Add(new ScenarioPair("Content-Type", tab.BodyMode == BodyMode.Json
                ? "application/json"
                : "application/xml"));
        }

        var expected = tab.ResponseContracts.Select(contract => contract.Status)
            .FirstOrDefault(status => status.Length == 3 && status[0] == '2' && status.All(char.IsDigit));
        IReadOnlyList<ScenarioAssertion> assertions = expected is not null
            ? [new(ScenarioAssertionKind.Status, expected, null, null)] : [];
        if (additionalAssertion is not null)
            assertions = [..assertions, additionalAssertion];
        return new ScenarioStep(
            tab.Name, tab.Method, tab.Url, ToScenarioPairs(tab.QueryParams), headers,
            tab.BodyMode == BodyMode.None ? string.Empty : tab.BodyContent, assertions, [], tab.OauthProfile, tab.ResponseContracts);
    }

    private void AppendScenarioStep(ScenarioStep step)
    {
        var editor = ScenarioStepViewModel.From(step);
        var validated = editor.Build();
        if (!validated.Succeeded)
        {
            StatusMessage = validated.Error ?? "Check the request before adding it to the scenario.";
            return;
        }

        editor.IsExpanded = true;
        Scenario.Steps.Add(editor);
        Scenario.Results.Clear();
        Scenario.Summary = null;
        Scenario.Message = "Request added. Add assertions and review the step before running.";
        ShowScenario();
    }

    [RelayCommand]
    private void OpenScenarioStep(ScenarioStepResultViewModel? result)
    {
        if (result is null)
        {
            return;
        }

        var step = result.Request;
        var tab = CreateTab();
        tab.LoadScratch();
        tab.Name = step.Name;
        tab.Method = step.Method;
        tab.Url = step.Url;
        tab.OauthProfile = step.OAuthProfile;
        tab.QueryParams.Clear();
        foreach (var pair in step.Query)
        {
            tab.QueryParams.Add(new KeyValueRowViewModel { Key = pair.Key, Value = pair.Value });
        }

        tab.Headers.Clear();
        foreach (var pair in step.Headers)
        {
            tab.Headers.Add(new KeyValueRowViewModel { Key = pair.Key, Value = pair.Value });
        }

        var body = step.CreateRequestBody();
        tab.BodyMode = body.Mode;
        tab.BodyContent = body.RawContent;
        tab.BodyContentType = body.ContentType;
        tab.ResponseContracts = body.ResponseContracts;

        OpenTabs.Add(tab);
        SelectedTab = tab;
        ShowRequest();
    }

    private static List<ScenarioPair> ToScenarioPairs(IEnumerable<KeyValueRowViewModel> rows) =>
        rows.Where(row => row.Enabled && !string.IsNullOrWhiteSpace(row.Key))
            .Select(row => new ScenarioPair(row.Key, row.Value))
            .ToList();

    private bool CanDraftScenario() => !Scenario.IsBusy;

    [RelayCommand(CanExecute = nameof(CanDraftScenario))]
    private async Task DraftScenarioAsync(Func<DraftContext, CancellationToken, Task<DraftSharing>>? review)
    {
        var tab = SelectedTab;
        var environment = SelectedEnvironment?.Id;
        var workspace = WorkspaceId;
        var evidence = tab is { IsDeferred: false } && !string.IsNullOrWhiteSpace(tab.Url)
            ? DraftEvidence.Capture(tab.RequestId, tab.Method, tab.Url, tab.ResponseContracts, tab.LatestResponse)
            : null;
        await Scenario.DraftAsync(environment, review, evidence, () =>
            WorkspaceId == workspace && SelectedEnvironment?.Id == environment && SelectedTab == tab, workspace);
        StatusMessage = string.IsNullOrWhiteSpace(Scenario.Message) ? StatusMessage : Scenario.Message;
    }

    private bool CanRunScenario() => Scenario.CanRun;

    [RelayCommand(CanExecute = nameof(CanRunScenario))]
    private async Task RunScenarioAsync(Func<ScenarioApproval, CancellationToken, Task<bool>>? confirmOrigin)
    {
        await Scenario.RunAsync(WorkspaceId, SelectedEnvironment?.Id, confirmOrigin);
        await RefreshHistoryAsync();
        StatusMessage = string.IsNullOrWhiteSpace(Scenario.Message) ? StatusMessage : Scenario.Message;
    }

    partial void OnIsHistoryOpenChanged(bool value)
    {
        if (value)
        {
            RefreshHistoryCommand.Execute(null);
        }
    }

    partial void OnWorkspaceIdChanged(Guid value) => Scenario.CancelStaleDraft();

    partial void OnSelectedEnvironmentChanged(EnvironmentDto? value) => Scenario.CancelStaleDraft();

    partial void OnSelectedTabChanged(RequestTabViewModel? oldValue, RequestTabViewModel? newValue)
    {
        Scenario.CancelStaleDraft();
        if (oldValue is not null)
        {
            oldValue.IsActive = false;
        }

        if (newValue is not null)
        {
            newValue.IsActive = true;
            if (IsRequestMode && !IsBusy)
            {
                _ = LoadSessionTabAsync(newValue);
            }
        }
    }

    private async Task LoadSessionTabAsync(RequestTabViewModel tab)
    {
        if (!tab.IsDeferred || tab.RequestId is not Guid id || !_loadingSessionTabs.Add(tab))
        {
            return;
        }

        try
        {
            var result = await _mediator.SendAsync(new GetRequestQuery(id));
            if (!OpenTabs.Contains(tab))
            {
                return;
            }

            if (result.Succeeded && result.Value is { } detail)
            {
                tab.LoadFromDetail(detail);
            }
            else
            {
                StatusMessage = result.Error ?? "Could not restore the request tab.";
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Could not restore a request tab");
            StatusMessage = "Could not restore the request tab.";
        }
        finally
        {
            _loadingSessionTabs.Remove(tab);
        }
    }

    private RequestTabViewModel CreateTab()
    {
        var tab = new RequestTabViewModel(_mediator, () => SelectedEnvironment?.Id, () => WorkspaceId);
        tab.Sent += OnTabSent;
        return tab;
    }

    private async void OnTabSent(object? sender, EventArgs args) => await RefreshHistoryAsync();

    private static Guid? ResolveCollectionId(TreeNodeViewModel? node) => node?.Kind switch
    {
        TreeNodeKind.Collection => node.Id,
        TreeNodeKind.Folder or TreeNodeKind.Request => node.CollectionId,
        _ => null
    };

    private static TreeNodeViewModel MapCollection(CollectionTreeDto collection)
    {
        var node = new TreeNodeViewModel
        {
            Id = collection.Id,
            CollectionId = collection.Id,
            Name = collection.Name,
            Kind = TreeNodeKind.Collection,
            IsExpanded = true
        };

        foreach (var folder in collection.Folders)
        {
            node.Children.Add(MapFolder(folder, collection.Id));
        }

        foreach (var request in collection.Requests)
        {
            node.Children.Add(MapRequest(request, collection.Id));
        }

        return node;
    }

    private static TreeNodeViewModel MapFolder(FolderNodeDto folder, Guid collectionId)
    {
        var node = new TreeNodeViewModel
        {
            Id = folder.Id,
            CollectionId = collectionId,
            ParentId = folder.ParentFolderId,
            Name = folder.Name,
            Kind = TreeNodeKind.Folder,
            IsExpanded = true
        };

        foreach (var child in folder.Children)
        {
            node.Children.Add(MapFolder(child, collectionId));
        }

        foreach (var request in folder.Requests)
        {
            node.Children.Add(MapRequest(request, collectionId));
        }

        return node;
    }

    private static TreeNodeViewModel MapRequest(RequestNodeDto request, Guid collectionId) => new()
    {
        Id = request.Id,
        CollectionId = collectionId,
        ParentId = request.FolderId,
        Name = request.Name,
        Kind = TreeNodeKind.Request,
        Method = request.Method
    };

    private static void ApplyKeyValues(ObservableCollection<KeyValueRowViewModel> target, JsonElement array)
    {
        target.Clear();
        if (array.ValueKind != JsonValueKind.Array)
        {
            target.Add(new KeyValueRowViewModel());
            return;
        }

        foreach (var item in array.EnumerateArray())
        {
            target.Add(new KeyValueRowViewModel
            {
                Key = item.TryGetProperty("Key", out var k) ? k.GetString() ?? string.Empty : string.Empty,
                Value = item.TryGetProperty("Value", out var v) ? v.GetString() ?? string.Empty : string.Empty,
                Enabled = !item.TryGetProperty("Enabled", out var e) || e.GetBoolean()
            });
        }

        if (target.Count == 0)
        {
            target.Add(new KeyValueRowViewModel());
        }
    }
}

public enum WorkbenchMode
{
    Home,
    Scenario,
    Request
}

