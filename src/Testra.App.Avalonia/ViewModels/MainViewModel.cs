using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;
using Testra.Application.Features.Environments;
using Testra.Application.Features.History;
using Testra.Application.Features.ImportExport;
using Testra.Application.Features.Settings;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.App.Avalonia.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IMediator _mediator;

    public MainViewModel(IMediator mediator)
    {
        _mediator = mediator;
    }

    public ObservableCollection<TreeNodeViewModel> CollectionTree { get; } = [];
    public ObservableCollection<RequestTabViewModel> OpenTabs { get; } = [];
    public ObservableCollection<EnvironmentDto> Environments { get; } = [];
    public ObservableCollection<HistoryItemDto> HistoryItems { get; } = [];

    [ObservableProperty] private Guid _workspaceId;
    [ObservableProperty] private RequestTabViewModel? _selectedTab;
    [ObservableProperty] private TreeNodeViewModel? _selectedNode;
    [ObservableProperty] private EnvironmentDto? _selectedEnvironment;
    [ObservableProperty] private string _statusMessage = "Welcome to Testra";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isHistoryOpen;
    [ObservableProperty] private double _sidebarWidth = 280;
    [ObservableProperty] private double _responseHeight = 280;

    public bool HasCollections => CollectionTree.Count > 0;

    public bool HasHistory => HistoryItems.Count > 0;

    public async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            var workspace = await _mediator.SendAsync(new GetWorkspaceIdQuery());
            if (!workspace.Succeeded || workspace.Value == Guid.Empty)
            {
                StatusMessage = workspace.Error ?? "Failed to load workspace.";
                return;
            }

            WorkspaceId = workspace.Value;
            await RefreshCollectionsAsync();
            await RefreshEnvironmentsAsync();
            await RefreshHistoryAsync();

            if (OpenTabs.Count == 0)
            {
                OpenScratchTab();
            }

            StatusMessage = "Ready";
        }
        finally
        {
            IsBusy = false;
        }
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

        CollectionTree.Clear();
        foreach (var collection in result.Value)
        {
            CollectionTree.Add(MapCollection(collection));
        }

        OnPropertyChanged(nameof(HasCollections));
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
    private async Task RefreshHistoryAsync()
    {
        var result = await _mediator.SendAsync(new GetHistoryQuery(WorkspaceId));
        if (!result.Succeeded || result.Value is null)
        {
            return;
        }

        HistoryItems.Clear();
        foreach (var item in result.Value)
        {
            HistoryItems.Add(item);
        }

        OnPropertyChanged(nameof(HasHistory));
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
        await OpenRequestAsync(created.Value.Id);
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

        try
        {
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

            OpenTabs.Add(tab);
            SelectedTab = tab;
            IsHistoryOpen = false;
        }
        catch
        {
            StatusMessage = "Could not reopen history item.";
        }
    }

    [RelayCommand]
    private async Task ImportCollectionAsync(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        var result = await _mediator.SendAsync(new ImportPostmanCollectionCommand(WorkspaceId, json));
        if (result.Succeeded)
        {
            await RefreshCollectionsAsync();
            StatusMessage = "Collection imported";
        }
        else
        {
            StatusMessage = result.Error ?? "Import failed.";
        }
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
        if (SelectedTab is null)
        {
            return;
        }

        if (SelectedTab.CollectionId is null)
        {
            var collection = await _mediator.SendAsync(new CreateCollectionCommand(WorkspaceId, "My Collection"));
            if (collection.Succeeded && collection.Value is not null)
            {
                SelectedTab.CollectionId = collection.Value.Id;
            }
        }

        await SelectedTab.SaveCommand.ExecuteAsync(null);
        await RefreshCollectionsAsync();
        await RefreshHistoryAsync();
    }

    [RelayCommand]
    private async Task SendSelectedTabAsync()
    {
        if (SelectedTab is null)
        {
            return;
        }

        await SelectedTab.SendCommand.ExecuteAsync(null);
        await RefreshHistoryAsync();
    }

    [RelayCommand]
    private void ToggleHistory()
    {
        IsHistoryOpen = !IsHistoryOpen;
    }

    partial void OnSelectedNodeChanged(TreeNodeViewModel? value)
    {
        if (value?.Kind == TreeNodeKind.Request)
        {
            _ = OpenRequestAsync(value.Id);
        }
    }

    partial void OnSelectedTabChanged(RequestTabViewModel? value)
    {
        foreach (var tab in OpenTabs)
        {
            tab.IsActive = ReferenceEquals(tab, value);
        }
    }

    private RequestTabViewModel CreateTab() =>
        new(_mediator, () => SelectedEnvironment?.Id, () => WorkspaceId);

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

