using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Testra.App.Avalonia.Services;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;
using Testra.Application.Features.Requests;
using Testra.Domain.Enums;
using Testra.Domain.ValueObjects;

namespace Testra.App.Avalonia.ViewModels;

public partial class RequestTabViewModel : ObservableObject
{
    private readonly IMediator _mediator;
    private readonly Func<Guid?> _getActiveEnvironmentId;
    private readonly Func<Guid> _getWorkspaceId;
    private long _responseRevision = -1;
    private Guid? _responseEnvironment;
    internal bool ResponseIsCurrent => LatestResponse != null && Revision == _responseRevision &&
        _getActiveEnvironmentId() == _responseEnvironment;

    public Testra.Application.Features.Responses.ResponseSnapshot? LatestResponse { get; private set; }

    private string? _protectedPostmanTests;
    public IReadOnlyList<ResponseContract> ResponseContracts { get; set; } = [];
    private string _savedFingerprint = string.Empty;
    private CancellationTokenSource? _sendCts;

    public RequestTabViewModel(
        IMediator mediator,
        Func<Guid?> getActiveEnvironmentId,
        Func<Guid> getWorkspaceId)
    {
        _mediator = mediator;
        _getActiveEnvironmentId = getActiveEnvironmentId;
        _getWorkspaceId = getWorkspaceId;
        Methods = Enum.GetValues<HttpMethodType>().ToList();
        AuthTypes = Enum.GetValues<AuthType>().ToList();
        BodyModes = Enum.GetValues<BodyMode>().ToList();
        ApiKeyLocations = Enum.GetValues<ApiKeyLocation>().ToList();
        EnsureBlankRows();
    }

    public ObservableCollection<KeyValueRowViewModel> QueryParams { get; } = [];
    public ObservableCollection<KeyValueRowViewModel> Headers { get; } = [];
    public ObservableCollection<KeyValueRowViewModel> FormFields { get; } = [];
    public IReadOnlyList<HttpMethodType> Methods { get; }
    public IReadOnlyList<AuthType> AuthTypes { get; }
    public IReadOnlyList<BodyMode> BodyModes { get; }
    public IReadOnlyList<ApiKeyLocation> ApiKeyLocations { get; }

    [ObservableProperty] private bool _isDeferred;

    public void DeferSessionTab(TreeNodeViewModel node, int editorTab)
    {
        LoadScratch(node.CollectionId, node.ParentId);
        RequestId = node.Id;
        Name = node.Name;
        Method = node.Method ?? HttpMethodType.Get;
        SelectedEditorTab = editorTab;
        IsDirty = false;
        IsDeferred = true;
    }

    [ObservableProperty] private Guid? _requestId;

    /// <summary>
    /// Set when the tab was materialised from a history entry, so the same entry maps to a
    /// single tab instead of stacking duplicates on every reopen.
    /// </summary>
    [ObservableProperty] private Guid? _historyId;
    [ObservableProperty] private Guid? _collectionId;

    /// <summary>
    /// Collection created on behalf of this tab when it was saved without one. Kept so repeated
    /// saves of the same tab reuse the collection instead of creating duplicates.
    /// </summary>
    public Guid? PendingCollectionId { get; set; }

    [ObservableProperty] private Guid? _folderId;
    [ObservableProperty] private string _name = "Untitled";
    [ObservableProperty] private HttpMethodType _method = HttpMethodType.Get;
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private BodyMode _bodyMode = BodyMode.None;
    [ObservableProperty] private string _bodyContent = string.Empty;
    [ObservableProperty] private string _bodyContentType = "application/json";
    [ObservableProperty] private AuthType _authType = AuthType.None;
    [ObservableProperty] private string? _oauthProfile;
    partial void OnOauthProfileChanged(string? value) => MarkDirtyIfNeeded();
    [ObservableProperty] private string _bearerToken = string.Empty;
    [ObservableProperty] private string _basicUsername = string.Empty;
    [ObservableProperty] private string _basicPassword = string.Empty;
    [ObservableProperty] private string _apiKeyName = "X-Api-Key";
    [ObservableProperty] private string _apiKeyValue = string.Empty;
    [ObservableProperty] private ApiKeyLocation _apiKeyLocation = ApiKeyLocation.Header;
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private bool _isSending;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private string _responseBody = string.Empty;
    [ObservableProperty] private string _responseBodyFull = string.Empty;
    [ObservableProperty] private string? _responseBodyNote;
    [ObservableProperty] private bool _isResponseBodyPartial;
    [ObservableProperty] private string _responseHeadersText = string.Empty;
    [ObservableProperty] private string _responseMeta = string.Empty;
    [ObservableProperty] private int? _statusCode;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private int _selectedEditorTab;
    [ObservableProperty] private int _selectedResponseTab;
    [ObservableProperty] private bool _isActive;

    private const int PrettyTab = 0;
    private const int RawTab = 1;
    private const int JsonTreeTab = 3;
    private IReadOnlyList<JsonResponseNode>? _responseJsonTree;
    private string? _rawResponsePreview;
    private string? _prettyPreviewSource;
    private string? _responseContractNote;

    public IReadOnlyList<JsonResponseNode> ResponseJsonTree =>
        IsActive && SelectedResponseTab == JsonTreeTab
            ? _responseJsonTree ??= JsonResponseNode.Parse(ResponseBodyFull)
            : [];

    public bool HasResponseJsonTree => ResponseJsonTree.Count > 0;

    public string TabTitle => IsDirty ? $"{Name} *" : Name;

    public string MethodDisplay => Method.ToString().ToUpperInvariant();

    public bool HasResponse => ResponseBodyFull.Length > 0 || ResponseBody.Length > 0 ||
        StatusCode is not null || !string.IsNullOrWhiteSpace(ErrorMessage);

    public string RawResponsePreview => IsActive && SelectedResponseTab == RawTab
        ? _rawResponsePreview ??= ResponseBodyFormatter.Bound(ResponseBodyFull)
        : string.Empty;

    public bool HasBodyNote => !string.IsNullOrEmpty(ResponseBodyNote);

    public bool IsBearerAuth => AuthType == AuthType.Bearer;

    public bool IsBasicAuth => AuthType == AuthType.Basic;

    public bool IsApiKeyAuth => AuthType == AuthType.ApiKey;

    public bool IsNoAuth => AuthType == AuthType.None;

    public string StatusBrushKey => StatusCode switch
    {
        >= 200 and < 300 => "TestraSuccessBrush",
        >= 300 and < 400 => "TestraWarningBrush",
        >= 400 => "TestraDangerBrush",
        _ => "TestraTextSecondaryBrush"
    };

    partial void OnNameChanged(string value)
    {
        OnPropertyChanged(nameof(TabTitle));
        MarkDirtyIfNeeded();
    }

    partial void OnMethodChanged(HttpMethodType value)
    {
        OnPropertyChanged(nameof(MethodDisplay));
        MarkDirtyIfNeeded();
    }

    partial void OnUrlChanged(string value) => MarkDirtyIfNeeded();
    partial void OnBodyModeChanged(BodyMode value) => MarkDirtyIfNeeded();
    partial void OnBodyContentChanged(string value) => MarkDirtyIfNeeded();

    partial void OnAuthTypeChanged(AuthType value)
    {
        OnPropertyChanged(nameof(IsBearerAuth));
        OnPropertyChanged(nameof(IsBasicAuth));
        OnPropertyChanged(nameof(IsApiKeyAuth));
        OnPropertyChanged(nameof(IsNoAuth));
        MarkDirtyIfNeeded();
    }

    partial void OnResponseBodyChanged(string value)
    {
        OnPropertyChanged(nameof(HasResponse));
    }

    partial void OnResponseBodyFullChanged(string value)
    {
        OnPropertyChanged(nameof(HasResponse));
        UpdateResponseView();
    }

    partial void OnSelectedResponseTabChanged(int value) => UpdateResponseView();

    partial void OnIsActiveChanged(bool value) => UpdateResponseView();

    private void UpdateResponseView()
    {
        _rawResponsePreview = null;
        _responseJsonTree = null;
        _prettyPreviewSource = null;
        ResponseBody = string.Empty;
        IsResponseBodyPartial = false;
        ResponseBodyNote = _responseContractNote;
        if (IsActive && SelectedResponseTab == RawTab &&
            ResponseBodyFull.Length > ResponseBodyFormatter.DefaultPreviewLimit)
        {
            IsResponseBodyPartial = true;
            ResponseBodyNote = CombineNote($"Preview limited to {ResponseBodyFormatter.DefaultPreviewLimit:N0} characters — use Copy for the full response.");
        }

        OnPropertyChanged(nameof(RawResponsePreview));
        OnPropertyChanged(nameof(ResponseJsonTree));
        OnPropertyChanged(nameof(HasResponseJsonTree));

        if (IsActive && SelectedResponseTab == PrettyTab && ResponseBodyFull.Length > 0)
        {
            _ = FormatPrettyPreviewAsync();
        }
    }

    private string? CombineNote(string? previewNote) =>
        string.IsNullOrWhiteSpace(previewNote) ? _responseContractNote
            : string.IsNullOrWhiteSpace(_responseContractNote) ? previewNote
            : $"{_responseContractNote} · {previewNote}";

    private async Task FormatPrettyPreviewAsync()
    {
        var source = ResponseBodyFull;
        _prettyPreviewSource = source;
        var formatted = await Task.Run(() => ResponseBodyFormatter.Format(source));
        if (ReferenceEquals(source, _prettyPreviewSource) && ReferenceEquals(source, ResponseBodyFull) &&
            IsActive && SelectedResponseTab == PrettyTab)
        {
            ResponseBody = formatted.Text;
            ResponseBodyNote = CombineNote(formatted.Note);
            IsResponseBodyPartial = formatted.IsPartial;
        }
    }

    partial void OnResponseBodyNoteChanged(string? value) => OnPropertyChanged(nameof(HasBodyNote));
    partial void OnStatusCodeChanged(int? value) => OnPropertyChanged(nameof(HasResponse));
    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasResponse));
    partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(TabTitle));

    public void LoadFromDetail(RequestDetailDto detail)
    {
        RequestId = detail.Id;
        HistoryId = null;
        CollectionId = detail.CollectionId;
        FolderId = detail.FolderId;
        Name = detail.Name;
        Method = detail.Method;
        Url = detail.Url;
        BodyMode = detail.Body.Mode;
        _protectedPostmanTests = detail.Body.ProtectedPostmanTests;
        ResponseContracts = detail.Body.ResponseContracts;
        BodyContent = detail.Body.RawContent;
        BodyContentType = detail.Body.ContentType;
        AuthType = detail.Auth.Type;
        BearerToken = detail.Auth.BearerToken;
        OauthProfile = detail.Auth.OAuthProfile;
        BasicUsername = detail.Auth.BasicUsername;
        BasicPassword = detail.Auth.BasicPassword;
        ApiKeyName = detail.Auth.ApiKeyName;
        ApiKeyValue = detail.Auth.ApiKeyValue;
        ApiKeyLocation = detail.Auth.ApiKeyLocation;

        ReplaceRows(QueryParams, detail.QueryParams);
        ReplaceRows(Headers, detail.Headers);
        ReplaceRows(FormFields, detail.Body.FormUrlEncoded);
        EnsureBlankRows();
        _savedFingerprint = ComputeFingerprint();
        IsDirty = false;
        IsDeferred = false;
    }

    internal RequestSessionTab CaptureSessionTab(bool includeSaved = false)
    {
        RequestDetailDto? draft = null;
        if (includeSaved || RequestId is null || IsDirty)
        {
            var body = BuildBody();
            body.FormUrlEncoded = FormFields.Select(row => row.ToModel()).ToList();
            draft = new RequestDetailDto(RequestId ?? Guid.Empty, CollectionId ?? Guid.Empty, FolderId,
                Name, Method, Url, QueryParams.Select(row => row.ToModel()).ToList(),
                Headers.Select(row => row.ToModel()).ToList(), body, BuildAuth());
        }

        return new RequestSessionTab(RequestId, draft, IsDirty, SelectedEditorTab);
    }

    internal void RestoreSessionDraft(RequestSessionTab session, RequestDetailDto draft)
    {
        LoadFromDetail(draft);
        RequestId = session.RequestId;
        CollectionId = draft.CollectionId == Guid.Empty ? null : draft.CollectionId;
        IsDirty = session.IsDirty;
        if (IsDirty)
        {
            _savedFingerprint = string.Empty;
        }

        SelectedEditorTab = session.EditorTab;
    }

    public void LoadScratch(Guid? collectionId = null, Guid? folderId = null)
    {
        RequestId = null;
        HistoryId = null;
        CollectionId = collectionId;
        FolderId = folderId;
        Name = "Untitled";
        Method = HttpMethodType.Get;
        Url = string.Empty;
        BodyMode = BodyMode.None;
        BodyContent = string.Empty;
        AuthType = AuthType.None;
        QueryParams.Clear();
        Headers.Clear();
        FormFields.Clear();
        EnsureBlankRows();
        ClearResponse();
        _savedFingerprint = ComputeFingerprint();
        IsDirty = false;
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        if (IsSending)
        {
            return;
        }

        _sendCts?.Cancel();
        using var sendCancellation = new CancellationTokenSource();
        _sendCts = sendCancellation;
        IsSending = true;
        StatusText = "Sending…";
        ErrorMessage = null;

        try
        {
            var sentRevision = Revision;
            var sentEnvironment = _getActiveEnvironmentId();
            var result = await _mediator.SendAsync(new SendRequestCommand(
                _getWorkspaceId(),
                RequestId,
                Name,
                CollectionId,
                _getActiveEnvironmentId(),
                Method,
                Url.Trim(),
                QueryParams.Where(r => !string.IsNullOrWhiteSpace(r.Key)).Select(r => r.ToModel()).ToList(),
                Headers.Where(r => !string.IsNullOrWhiteSpace(r.Key)).Select(r => r.ToModel()).ToList(),
                BuildBody(),
                BuildAuth(), InteractiveOAuth: true), sendCancellation.Token);

            if (!result.Succeeded || result.Value is null)
            {
                ErrorMessage = result.Error ?? "Send failed.";
                StatusText = "Failed";
                return;
            }

            var response = result.Value;

            _responseRevision = sentRevision;
            _responseEnvironment = sentEnvironment;
            LatestResponse = response.StatusCode is int status
                ? new(status, response.Body, response.BodyTruncated, response.Headers
                    .Select(h => new Testra.Application.Features.Responses.ResponseHeader(h.Key, h.Value)).ToArray())
                : null;
            StatusCode = response.StatusCode;
            _responseContractNote = response.ContractOutcome is { } check
                ? $"{check.Text} {check.Actual}".TrimEnd() : null;
            if (ReferenceEquals(ResponseBodyFull, response.Body))
            {
                UpdateResponseView();
            }
            else
            {
                ResponseBodyFull = response.Body;
            }
            ResponseHeadersText = string.Join(Environment.NewLine,
                response.Headers.Select(h => $"{h.Key}: {h.Value}"));
            ResponseMeta = response.Succeeded
                ? $"{response.StatusCode} {response.StatusReason}  ·  {response.DurationMs} ms  ·  {FormatSize(response.SizeBytes)}"
                  + (response.BodyTruncated ? "  ·  truncated" : string.Empty)
                : string.Empty;
            ErrorMessage = response.ErrorMessage;
            StatusText = response.Succeeded ? "Done" : "Error";
            OnPropertyChanged(nameof(StatusBrushKey));
        }
        catch (OperationCanceledException)
        {
            StatusText = "Cancelled";
        }
        finally
        {
            _sendCts = null;
            IsSending = false;
            // Every attempt is recorded in history, so let any listener refresh its list. This
            // keeps the drawer correct no matter which control started the send.
            Sent?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised after a send attempt completes, so history can be reloaded.</summary>
    public event EventHandler? Sent;

    [RelayCommand]
    private void CancelSend()
    {
        _sendCts?.Cancel();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (CollectionId is null)
        {
            ErrorMessage = "Save this request into a collection first.";
            return;
        }

        if (RequestId is null)
        {
            var created = await _mediator.SendAsync(new CreateRequestCommand(
                CollectionId.Value,
                FolderId,
                Name,
                Method,
                Url));

            if (!created.Succeeded || created.Value is null)
            {
                ErrorMessage = created.Error;
                return;
            }

            RequestId = created.Value.Id;
        }

        var saved = await _mediator.SendAsync(new SaveRequestCommand(
            RequestId.Value,
            Name,
            Method,
            Url,
            QueryParams.Where(r => !string.IsNullOrWhiteSpace(r.Key)).Select(r => r.ToModel()).ToList(),
            Headers.Where(r => !string.IsNullOrWhiteSpace(r.Key)).Select(r => r.ToModel()).ToList(),
            BuildBody(),
            BuildAuth(),
            FolderId));

        if (!saved.Succeeded)
        {
            ErrorMessage = saved.Error;
            return;
        }

        _savedFingerprint = ComputeFingerprint();
        IsDirty = false;
        StatusText = "Saved";
    }

    [RelayCommand]
    private void AddQueryRow() => QueryParams.Add(new KeyValueRowViewModel());

    [RelayCommand]
    private void AddHeaderRow() => Headers.Add(new KeyValueRowViewModel());

    [RelayCommand]
    private void AddFormRow() => FormFields.Add(new KeyValueRowViewModel());

    /// <summary>
    /// Removes a row. An empty collection would leave the table with no editable line, so a
    /// fresh blank row is appended to keep the editor usable.
    /// </summary>
    [RelayCommand]
    private void RemoveQueryRow(KeyValueRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        QueryParams.Remove(row);
        if (QueryParams.Count == 0)
        {
            QueryParams.Add(new KeyValueRowViewModel());
        }
    }

    [RelayCommand]
    private void RemoveHeaderRow(KeyValueRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        Headers.Remove(row);
        if (Headers.Count == 0)
        {
            Headers.Add(new KeyValueRowViewModel());
        }
    }

    [RelayCommand]
    private void RemoveFormRow(KeyValueRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        FormFields.Remove(row);
        if (FormFields.Count == 0)
        {
            FormFields.Add(new KeyValueRowViewModel());
        }
    }

    private RequestBody BuildBody() => new()
    {
        Mode = BodyMode,
        ProtectedPostmanTests = _protectedPostmanTests,
        ResponseContracts = [..ResponseContracts],
        RawContent = BodyContent,
        ContentType = BodyContentType,
        FormUrlEncoded = FormFields.Where(r => !string.IsNullOrWhiteSpace(r.Key)).Select(r => r.ToModel()).ToList()
    };

    private RequestAuth BuildAuth() => new()
    {
        Type = AuthType,
        BearerToken = BearerToken,
        OAuthProfile = OauthProfile,
        BasicUsername = BasicUsername,
        BasicPassword = BasicPassword,
        ApiKeyName = ApiKeyName,
        ApiKeyValue = ApiKeyValue,
        ApiKeyLocation = ApiKeyLocation
    };

    private void EnsureBlankRows()
    {
        if (QueryParams.Count == 0) QueryParams.Add(new KeyValueRowViewModel());
        if (Headers.Count == 0) Headers.Add(new KeyValueRowViewModel());
        if (FormFields.Count == 0) FormFields.Add(new KeyValueRowViewModel());
    }

    private static void ReplaceRows(ObservableCollection<KeyValueRowViewModel> target, IEnumerable<KeyValuePairItem> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(KeyValueRowViewModel.FromModel(item));
        }
    }

    private void ClearResponse()
    {
        ResponseBody = string.Empty;
        LatestResponse = null;
        _responseContractNote = null;
        ResponseBodyFull = string.Empty;
        ResponseBodyNote = string.Empty;
        ResponseHeadersText = string.Empty;
        ResponseMeta = string.Empty;
        StatusCode = null;
        ErrorMessage = null;
        StatusText = "Ready";
    }

    internal long Revision { get; private set; }

    private void MarkDirtyIfNeeded()
    {
        Revision++;
        if (string.IsNullOrEmpty(_savedFingerprint))
        {
            return;
        }

        // Fingerprinting allocates a string over the whole body, so it must never
        // run per keystroke on a large document. Mark dirty optimistically and
        // fall back to the exact comparison only for small editors.
        if (BodyContent.Length > FingerprintBodyLimit)
        {
            IsDirty = true;
            return;
        }

        IsDirty = ComputeFingerprint() != _savedFingerprint;
    }

    /// <summary>
    /// Bodies above this size are not included verbatim in dirty-check fingerprints.
    /// </summary>
    private const int FingerprintBodyLimit = 64 * 1024;

    private string ComputeFingerprint() =>
        $"{Name}|{Method}|{Url}|{BodyMode}|{BodyFingerprint()}|{AuthType}|{OauthProfile}|{BearerToken}|{BasicUsername}|{BasicPassword}|{ApiKeyName}|{ApiKeyValue}|{ApiKeyLocation}|{string.Join(';', QueryParams.Select(r => $"{r.Enabled}:{r.Key}={r.Value}"))}|{string.Join(';', Headers.Select(r => $"{r.Enabled}:{r.Key}={r.Value}"))}";

    /// <summary>
    /// Describes the body cheaply. For large bodies, only the length and the head
    /// and tail are sampled: building a full-length string or hashing megabytes on
    /// every keystroke would itself stall the UI thread.
    /// </summary>
    private string BodyFingerprint()
    {
        const int sample = 512;

        if (BodyContent.Length <= FingerprintBodyLimit)
        {
            return BodyContent;
        }

        return $"len:{BodyContent.Length}|{BodyContent[..sample]}|{BodyContent[^sample..]}";
    }

    /// <summary>
    /// Body length (characters) below which the response is pretty-printed and
    /// rendered with wrapping. Long wrapped text runs are expensive to lay out,
    /// so anything larger is shown unwrapped and preview-capped instead.
    /// </summary>

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.0} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.00} MB"
    };
}
