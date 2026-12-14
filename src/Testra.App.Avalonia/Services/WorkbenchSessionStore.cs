using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;
using Testra.Application.DTOs;

namespace Testra.App.Avalonia.Services;

public sealed class WorkbenchSessionStore(
    IAppDataPathProvider paths,
    ISecretProtector secrets,
    ILogger<WorkbenchSessionStore> logger)
{
    private string SessionPath => Path.Combine(paths.GetRootPath(), "workbench-v1.session");

    internal WorkbenchSession? Read()
    {
        try
        {
            var session = JsonSerializer.Deserialize<WorkbenchSession>(secrets.Unprotect(File.ReadAllText(SessionPath)));
            return session is { Tabs: not null, ScenarioDescription: not null, ScenarioSteps: not null }
                ? session
                : null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            logger.LogWarning("Could not restore the desktop session ({ErrorType}).", ex.GetType().Name);
            return null;
        }
    }

    internal void Write(WorkbenchSession session)
    {
        var temporary = $"{SessionPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, secrets.Protect(JsonSerializer.Serialize(session)));
            File.Move(temporary, SessionPath, overwrite: true);
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            logger.LogWarning("Could not save the desktop session ({ErrorType}).", ex.GetType().Name);
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug("Could not remove the temporary desktop session file.");
            }
        }
    }

    private static bool IsStorageError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or CryptographicException or FormatException or JsonException;
}

internal sealed record WorkbenchSession(
    Guid WorkspaceId,
    int SelectedTab,
    IReadOnlyList<RequestSessionTab> Tabs,
    string ScenarioDescription,
    IReadOnlyList<ScenarioSessionStep> ScenarioSteps, string? LastView = null);

internal sealed record RequestSessionTab(
    Guid? RequestId, RequestDetailDto? Draft, bool IsDirty, int EditorTab);

internal sealed record ScenarioSessionStep(
    string Name, string Method, string Url, string Query, string Headers, string Body,
    string Assertions, string Captures, bool IsExpanded, string? OAuthProfile = null,
    IReadOnlyList<Testra.Domain.ValueObjects.ResponseContract>? ResponseContracts = null, bool RequiresApproval = false);
