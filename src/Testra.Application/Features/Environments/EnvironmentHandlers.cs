using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Domain.Entities;
using EnvironmentEntity = Testra.Domain.Entities.Environment;

namespace Testra.Application.Features.Environments;

public sealed record GetEnvironmentsQuery(Guid WorkspaceId) : IRequest<Result<IReadOnlyList<EnvironmentDto>>>;

public sealed class GetEnvironmentsHandler(IEnvironmentRepository environments, ISecretProtector secrets)
    : IRequestHandler<GetEnvironmentsQuery, Result<IReadOnlyList<EnvironmentDto>>>
{
    public async Task<Result<IReadOnlyList<EnvironmentDto>>> HandleAsync(
        GetEnvironmentsQuery request,
        CancellationToken cancellationToken = default)
    {
        var items = await environments.GetAllAsync(request.WorkspaceId, cancellationToken);
        var dtos = items.Select(e => Map(e, secrets)).ToList();
        return Result.Success<IReadOnlyList<EnvironmentDto>>(dtos);
    }

    internal static EnvironmentDto Map(EnvironmentEntity environment, ISecretProtector secrets) =>
        new(
            environment.Id,
            environment.Name,
            environment.Variables.Select(v => new VariableDto(
                v.Id,
                v.Key,
                v.IsSecret ? secrets.Unprotect(v.Value) : v.Value,
                v.IsEnabled,
                v.IsSecret)).ToList());
}

public sealed record CreateEnvironmentCommand(Guid WorkspaceId, string Name)
    : IRequest<Result<EnvironmentDto>>;

public sealed class CreateEnvironmentHandler(IEnvironmentRepository environments, ISecretProtector secrets)
    : IRequestHandler<CreateEnvironmentCommand, Result<EnvironmentDto>>
{
    public async Task<Result<EnvironmentDto>> HandleAsync(
        CreateEnvironmentCommand request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<EnvironmentDto>("Environment name is required.");
        }

        var environment = new EnvironmentEntity
        {
            WorkspaceId = request.WorkspaceId,
            Name = request.Name.Trim()
        };

        await environments.AddAsync(environment, cancellationToken);
        return Result.Success(GetEnvironmentsHandler.Map(environment, secrets));
    }
}

public sealed record SaveEnvironmentCommand(
    Guid Id,
    string Name,
    IReadOnlyList<VariableDto> Variables) : IRequest<Result<EnvironmentDto>>;

public sealed class SaveEnvironmentHandler(IEnvironmentRepository environments, ISecretProtector secrets)
    : IRequestHandler<SaveEnvironmentCommand, Result<EnvironmentDto>>
{
    public async Task<Result<EnvironmentDto>> HandleAsync(
        SaveEnvironmentCommand request,
        CancellationToken cancellationToken = default)
    {
        var environment = await environments.GetByIdAsync(request.Id, cancellationToken);
        if (environment is null)
        {
            return Result.Failure<EnvironmentDto>("Environment not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<EnvironmentDto>("Environment name is required.");
        }

        environment.Name = request.Name.Trim();
        environment.Variables = request.Variables.Select(v => new Variable
        {
            Id = v.Id == Guid.Empty ? Guid.NewGuid() : v.Id,
            EnvironmentId = environment.Id,
            Key = v.Key,
            Value = v.IsSecret ? secrets.Protect(v.Value) : v.Value,
            IsEnabled = v.IsEnabled,
            IsSecret = v.IsSecret
        }).ToList();
        environment.Touch();

        await environments.UpdateAsync(environment, cancellationToken);
        return Result.Success(GetEnvironmentsHandler.Map(environment, secrets));
    }
}

public sealed record DeleteEnvironmentCommand(Guid Id) : IRequest<Result>;

public sealed class DeleteEnvironmentHandler(IEnvironmentRepository environments, IWorkspaceRepository workspaces)
    : IRequestHandler<DeleteEnvironmentCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteEnvironmentCommand request, CancellationToken cancellationToken = default)
    {
        var environment = await environments.GetByIdAsync(request.Id, cancellationToken);
        if (environment is null)
        {
            return Result.Failure("Environment not found.");
        }

        var workspace = await workspaces.GetDefaultAsync(cancellationToken);
        if (workspace.ActiveEnvironmentId == request.Id)
        {
            workspace.ActiveEnvironmentId = null;
            await workspaces.UpdateAsync(workspace, cancellationToken);
        }

        await environments.DeleteAsync(request.Id, cancellationToken);
        return Result.Success();
    }
}

public sealed record SetActiveEnvironmentCommand(Guid WorkspaceId, Guid? EnvironmentId) : IRequest<Result>;

public sealed class SetActiveEnvironmentHandler(IWorkspaceRepository workspaces, IEnvironmentRepository environments)
    : IRequestHandler<SetActiveEnvironmentCommand, Result>
{
    public async Task<Result> HandleAsync(
        SetActiveEnvironmentCommand request,
        CancellationToken cancellationToken = default)
    {
        if (request.EnvironmentId is not null)
        {
            var env = await environments.GetByIdAsync(request.EnvironmentId.Value, cancellationToken);
            if (env is null)
            {
                return Result.Failure("Environment not found.");
            }
        }

        var workspace = await workspaces.GetDefaultAsync(cancellationToken);
        workspace.ActiveEnvironmentId = request.EnvironmentId;
        workspace.Touch();
        await workspaces.UpdateAsync(workspace, cancellationToken);
        return Result.Success();
    }
}

public sealed record GetActiveEnvironmentIdQuery : IRequest<Result<Guid?>>;

public sealed class GetActiveEnvironmentIdHandler(IWorkspaceRepository workspaces)
    : IRequestHandler<GetActiveEnvironmentIdQuery, Result<Guid?>>
{
    public async Task<Result<Guid?>> HandleAsync(
        GetActiveEnvironmentIdQuery request,
        CancellationToken cancellationToken = default)
    {
        var workspace = await workspaces.GetDefaultAsync(cancellationToken);
        return Result.Success(workspace.ActiveEnvironmentId);
    }
}
