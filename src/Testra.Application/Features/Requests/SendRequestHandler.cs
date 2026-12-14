using System.Security.Cryptography;
using System.Text.Json;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Http;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Domain.Entities;
using Testra.Domain.Enums;
using Testra.Domain.Services;
using Testra.Domain.ValueObjects;

namespace Testra.Application.Features.Requests;

public sealed record SendRequestCommand(
    Guid WorkspaceId,
    Guid? RequestId,
    string RequestName,
    Guid? CollectionId,
    Guid? EnvironmentId,
    HttpMethodType Method,
    string Url,
    IReadOnlyList<KeyValuePairItem> QueryParams,
    IReadOnlyList<KeyValuePairItem> Headers,
    RequestBody Body,
    RequestAuth Auth,
    ScenarioExecutionPolicy? ScenarioPolicy = null,
    IReadOnlyList<Variable>? RuntimeVariables = null,
    string? HistoryUrl = null,
    Func<string, CancellationToken, Task<bool>>? ConfirmScenarioOrigin = null,
    bool InteractiveOAuth = false, IReadOnlyList<Variable>? LoadedCollectionVariables = null,
    Scenarios.StepEvidence? Evidence = null) : IRequest<Result<SendRequestResultDto>>;

public sealed class SendRequestHandler(
    IHttpRequestExecutor executor,
    IHistoryRepository history,
    IEnvironmentRepository environments,
    ICollectionRepository collections,
    IWorkspaceRepository workspaces,
    IClock clock,
    VariableResolver variableResolver,
    AuthApplicator authApplicator,
    ISecretProtector secrets,
    IOAuthTokens? oauth = null, IResponseContractValidator? contractValidator = null)
    : IRequestHandler<SendRequestCommand, Result<SendRequestResultDto>>
{
    public async Task<Result<SendRequestResultDto>> HandleAsync(
        SendRequestCommand request,
        CancellationToken cancellationToken = default)
    {
        var settings = await workspaces.GetSettingsAsync(cancellationToken);
        IReadOnlyList<Variable> envVars;
        try
        {
            envVars = await LoadEnvironmentVariablesAsync(request.EnvironmentId, cancellationToken);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return Result.Failure<SendRequestResultDto>("An environment secret could not be unlocked. Re-enter it in the environment editor.");
        }
        var collectionVars = request.LoadedCollectionVariables ?? await LoadCollectionVariablesAsync(request.CollectionId, cancellationToken);
        var globals = await workspaces.GetGlobalVariablesAsync(request.WorkspaceId, cancellationToken);

        try
        {
            foreach (var variable in globals.Concat(request.LoadedCollectionVariables is null ? collectionVars : []).Where(v => v.IsEnabled && v.IsSecret))
                variable.Value = secrets.Unprotect(variable.Value);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return Result.Failure<SendRequestResultDto>("An imported secret could not be unlocked.");
        }

        var effectiveEnvironment = request.RuntimeVariables is { } runtime
            ? envVars.Concat(runtime)
            : envVars;
        var context = variableResolver.BuildContext(effectiveEnvironment, collectionVars, globals);

        request.Evidence?.Observe(context, request.RuntimeVariables, envVars, collectionVars);
        var resolvedUrl = variableResolver.Resolve(request.Url, context);
        var query = CloneAndResolve(request.QueryParams, context);
        var headers = CloneAndResolve(request.Headers, context);
        var body = ResolveBody(request.Body, context);
        var auth = ResolveAuth(request.Auth, context);

        authApplicator.Apply(auth, headers, query);
        resolvedUrl = AppendQueryString(resolvedUrl, query);

        if (request.ScenarioPolicy is { } policy)
        {
            if (!policy.Allows(resolvedUrl))
            {
                return Result.Failure<SendRequestResultDto>("Scenario destination is invalid or blocked by policy.");
            }

            if (policy.ControlsRedirects && headers.Any(header => header.Enabled &&
                header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)))
            {
                return Result.Failure<SendRequestResultDto>("Scenario destination policy prohibits overriding the Host header.");
            }
            var destination = new Uri(resolvedUrl);
            request.Evidence?.RecordOrigin(destination);
            if (policy.RequiresConfirmation(destination.IdnHost) &&
                (request.ConfirmScenarioOrigin is null ||
                 !await request.ConfirmScenarioOrigin(destination.GetLeftPart(UriPartial.Authority), cancellationToken)))
            {
                return Result.Failure<SendRequestResultDto>("Scenario destination requires confirmation.");
            }
        }

        var oauthApplied = false;
        try
        {
            if (oauth is not null && request.Auth.Type == AuthType.None &&
                Uri.TryCreate(resolvedUrl, UriKind.Absolute, out var target))
            {
                var profile = request.Auth.OAuthProfile;
                var token = await oauth.GetAsync(profile, request.CollectionId, target,
                    request.InteractiveOAuth, cancellationToken);
                if (token is not null)
                {
                    if (headers.Any(header => header.Enabled && header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)))
                    {
                        return Result.Failure<SendRequestResultDto>("OAuth-capable requests cannot override the Host header.");
                    }
                    headers.RemoveAll(header => header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase));
                    headers.Add(new KeyValuePairItem { Key = "Authorization", Value = $"Bearer {token}", Enabled = true });
                    oauthApplied = true;
                }
            }
        }
        catch (InvalidOperationException ex)
        {
            return Result.Failure<SendRequestResultDto>(ex.Message);
        }

        var execution = await executor.ExecuteAsync(new HttpExecutionRequest
        {
            Method = request.Method,
            Url = resolvedUrl,
            Headers = headers,
            Body = body,
            TimeoutSeconds = settings.RequestTimeoutSeconds,
            ValidateSsl = oauthApplied || request.ScenarioPolicy?.ControlsRedirects == true || settings.ValidateSsl,
            FollowRedirects = !oauthApplied && request.ScenarioPolicy?.ControlsRedirects != true && settings.FollowRedirects,
            MaxResponseBodyBytes = settings.MaxResponseBodyBytes
        }, cancellationToken);

        // Keep the editable endpoint template, without URL credentials or query values.
        var historyUrl = (request.HistoryUrl ?? request.Url).Split('?', '#')[0];
        var authorityStart = historyUrl.IndexOf("://", StringComparison.Ordinal) + 3;
        if (authorityStart >= 3)
        {
            var authorityEnd = historyUrl.IndexOf('/', authorityStart);
            var authority = authorityEnd < 0 ? historyUrl[authorityStart..] : historyUrl[authorityStart..authorityEnd];
            var credentialsEnd = authority.LastIndexOf('@');
            if (credentialsEnd >= 0)
            {
                historyUrl = historyUrl.Remove(authorityStart, credentialsEnd + 1);
            }
        }

        var historyEntry = new HistoryEntry
        {
            WorkspaceId = request.WorkspaceId,
            RequestId = request.RequestId,
            RequestName = string.IsNullOrWhiteSpace(request.RequestName) ? historyUrl : request.RequestName,
            Method = request.Method,
            Url = historyUrl,
            RequestSnapshotJson = JsonSerializer.Serialize(new { Url = historyUrl }),
            StatusCode = execution.StatusCode,
            StatusReason = null,
            DurationMs = execution.DurationMs,
            ResponseSizeBytes = execution.SizeBytes,
            ErrorMessage = execution.Succeeded ? null : "Request did not complete.",
            ExecutedAt = clock.UtcNow
        };

        await history.AddAsync(historyEntry, cancellationToken);

        return Result.Success(new SendRequestResultDto(
            execution.Succeeded,
            execution.StatusCode,
            execution.StatusReason,
            execution.Headers,
            execution.Body,
            execution.ContentType,
            execution.DurationMs,
            execution.SizeBytes,
            execution.ErrorMessage,
            execution.BodyTruncated,
            historyEntry.Id,
            execution.Succeeded && request.Body.ResponseContracts.Count > 0
                ? contractValidator?.Validate(request.Body.ResponseContracts, execution.StatusCode, execution.ContentType,
                    execution.Body, execution.BodyTruncated) : null));
    }

    private async Task<IReadOnlyList<Variable>> LoadEnvironmentVariablesAsync(
        Guid? environmentId,
        CancellationToken cancellationToken)
    {
        if (environmentId is null)
        {
            return [];
        }

        var env = await environments.GetByIdAsync(environmentId.Value, cancellationToken);
        return env?.Variables.Select(variable => variable is { IsEnabled: true, IsSecret: true }
            ? new Variable
            {
                Key = variable.Key,
                Value = secrets.Unprotect(variable.Value),
                IsEnabled = true,
                IsSecret = true
            }
            : variable).ToList() ?? [];
    }

    private async Task<IReadOnlyList<Variable>> LoadCollectionVariablesAsync(
        Guid? collectionId,
        CancellationToken cancellationToken)
    {
        if (collectionId is null)
        {
            return [];
        }

        var collection = await collections.GetWithTreeAsync(collectionId.Value, cancellationToken);
        return collection?.Variables ?? [];
    }

    private List<KeyValuePairItem> CloneAndResolve(
        IEnumerable<KeyValuePairItem> items,
        VariableResolutionContext context) =>
        items.Select(item => new KeyValuePairItem
        {
            Id = item.Id,
            Key = variableResolver.Resolve(item.Key, context),
            Value = variableResolver.Resolve(item.Value, context),
            Description = item.Description,
            Enabled = item.Enabled
        }).ToList();

    private RequestBody ResolveBody(RequestBody body, VariableResolutionContext context) => new()
    {
        Mode = body.Mode,
        ContentType = variableResolver.Resolve(body.ContentType, context),
        RawContent = variableResolver.Resolve(body.RawContent, context),
        FormUrlEncoded = CloneAndResolve(body.FormUrlEncoded, context)
    };

    private RequestAuth ResolveAuth(RequestAuth auth, VariableResolutionContext context) => new()
    {
        Type = auth.Type,
        BearerToken = variableResolver.Resolve(auth.BearerToken, context),
        BasicUsername = variableResolver.Resolve(auth.BasicUsername, context),
        BasicPassword = variableResolver.Resolve(auth.BasicPassword, context),
        ApiKeyName = variableResolver.Resolve(auth.ApiKeyName, context),
        ApiKeyValue = variableResolver.Resolve(auth.ApiKeyValue, context),
        ApiKeyLocation = auth.ApiKeyLocation
    };

    private static string AppendQueryString(string url, IEnumerable<KeyValuePairItem> queryParams)
    {
        var enabled = queryParams.Where(q => q.Enabled && !string.IsNullOrWhiteSpace(q.Key)).ToList();
        if (enabled.Count == 0)
        {
            return url;
        }

        var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var query = string.Join("&", enabled.Select(q =>
            $"{Uri.EscapeDataString(q.Key)}={Uri.EscapeDataString(q.Value ?? string.Empty)}"));
        return $"{url}{separator}{query}";
    }
}
