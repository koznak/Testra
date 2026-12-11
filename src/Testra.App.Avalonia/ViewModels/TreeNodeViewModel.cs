using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Testra.Domain.Enums;

namespace Testra.App.Avalonia.ViewModels;

public enum TreeNodeKind
{
    Collection,
    Folder,
    Request
}

public partial class TreeNodeViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id;

    [ObservableProperty]
    private Guid? _collectionId;

    [ObservableProperty]
    private Guid? _parentId;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private TreeNodeKind _kind;

    [ObservableProperty]
    private HttpMethodType? _method;

    [ObservableProperty]
    private bool _isExpanded = true;

    public TreeNodeViewModel? VisibleParent { get; set; }
    public global::Avalonia.Thickness RowIndent { get; set; }
    public bool HasChildren => Children.Count > 0;

    public ObservableCollection<TreeNodeViewModel> Children { get; } = [];

    public string MethodLabel => Method?.ToString().ToUpperInvariant() ?? string.Empty;

    /// <summary>True for request rows, which show a method pill instead of a folder glyph.</summary>
    public bool IsRequest => Kind == TreeNodeKind.Request;

    /// <summary>Collection roots and plain folders are drawn with different glyphs.</summary>
    public bool IsFolder => Kind == TreeNodeKind.Folder;

    public bool IsCollection => Kind == TreeNodeKind.Collection;

    /// <summary>Row-level affordance: only containers can hold a nested request.</summary>
    public bool CanHoldChildren => Kind != TreeNodeKind.Request;
}
