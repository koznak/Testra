using Microsoft.Extensions.DependencyInjection;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Common;
using Testra.Application.DTOs;
using Testra.Application.Features.Collections;
using Testra.Application.Features.Environments;
using Testra.Application.Features.History;
using Testra.Application.Features.ImportExport;
using Testra.Application.Features.Requests;
using Testra.Application.Features.Scenarios;
using Testra.Application.Features.Settings;
using Testra.Domain.Services;

namespace Testra.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(new WorkspaceAiPolicy(System.Environment.GetEnvironmentVariable("TESTRA_AI_WORKSPACE_POLICY")));
        services.AddTransient<IRequestHandler<AssistantTask, Result<AssistantProposal>>, AssistantHandler>();
        services.AddSingleton(new ModelEndpointPolicy(System.Environment.GetEnvironmentVariable("TESTRA_AI_ALLOWED_ORIGINS")));
        services.AddSingleton(AiRollout.Read(System.Environment.GetEnvironmentVariable));
        services.AddSingleton<IAiProvider, ChatCompletionAdapter>();
        services.AddSingleton<IMediator, Mediator>();
        services.AddSingleton<VariableResolver>();
        services.AddSingleton<AuthApplicator>();
        services.AddSingleton(new ScenarioExecutionPolicy(
            System.Environment.GetEnvironmentVariable("TESTRA_SCENARIO_ALLOWED_HOSTS"),
            System.Environment.GetEnvironmentVariable("TESTRA_SCENARIO_CONFIRM_HOSTS")));

        services.AddTransient<IRequestHandler<GetCollectionsQuery, Result<IReadOnlyList<CollectionTreeDto>>>, GetCollectionsHandler>();
        services.AddTransient<IRequestHandler<CreateCollectionCommand, Result<CollectionTreeDto>>, CreateCollectionHandler>();
        services.AddTransient<IRequestHandler<RenameCollectionCommand, Result>, RenameCollectionHandler>();
        services.AddTransient<IRequestHandler<DeleteCollectionCommand, Result>, DeleteCollectionHandler>();
        services.AddTransient<IRequestHandler<CreateFolderCommand, Result<FolderNodeDto>>, CreateFolderHandler>();
        services.AddTransient<IRequestHandler<RenameFolderCommand, Result>, RenameFolderHandler>();
        services.AddTransient<IRequestHandler<DeleteFolderCommand, Result>, DeleteFolderHandler>();
        services.AddTransient<IRequestHandler<CreateRequestCommand, Result<RequestDetailDto>>, CreateRequestHandler>();
        services.AddTransient<IRequestHandler<GetRequestQuery, Result<RequestDetailDto>>, GetRequestHandler>();
        services.AddTransient<IRequestHandler<SaveRequestCommand, Result<RequestDetailDto>>, SaveRequestHandler>();
        services.AddTransient<IRequestHandler<DeleteRequestCommand, Result>, DeleteRequestHandler>();
        services.AddTransient<IRequestHandler<RenameRequestCommand, Result>, RenameRequestHandler>();

        services.AddTransient<IRequestHandler<SendRequestCommand, Result<SendRequestResultDto>>, SendRequestHandler>();

        services.AddTransient<IRequestHandler<GetEnvironmentsQuery, Result<IReadOnlyList<EnvironmentDto>>>, GetEnvironmentsHandler>();
        services.AddTransient<IRequestHandler<CreateEnvironmentCommand, Result<EnvironmentDto>>, CreateEnvironmentHandler>();
        services.AddTransient<IRequestHandler<SaveEnvironmentCommand, Result<EnvironmentDto>>, SaveEnvironmentHandler>();
        services.AddTransient<IRequestHandler<DeleteEnvironmentCommand, Result>, DeleteEnvironmentHandler>();
        services.AddTransient<IRequestHandler<SetActiveEnvironmentCommand, Result>, SetActiveEnvironmentHandler>();
        services.AddTransient<IRequestHandler<GetActiveEnvironmentIdQuery, Result<Guid?>>, GetActiveEnvironmentIdHandler>();

        services.AddTransient<IRequestHandler<GetHistoryQuery, Result<IReadOnlyList<HistoryItemDto>>>, GetHistoryHandler>();
        services.AddTransient<IRequestHandler<ClearHistoryCommand, Result>, ClearHistoryHandler>();
        services.AddTransient<IRequestHandler<GetHistoryItemQuery, Result<HistoryItemDto>>, GetHistoryItemHandler>();

        services.AddTransient<IRequestHandler<ImportOpenApiCommand, Result<CollectionTreeDto>>, ImportOpenApiHandler>();

        services.AddTransient<IRequestHandler<ExportPostmanCollectionCommand, Result<string>>, ExportPostmanCollectionHandler>();

        services.AddTransient<IRequestHandler<GetWorkspaceIdQuery, Result<Guid>>, GetWorkspaceIdHandler>();
        services.AddTransient<IRequestHandler<GetSettingsQuery, Result<AppSettingsDto>>, GetSettingsHandler>();
        services.AddTransient<IRequestHandler<SaveSettingsCommand, Result<AppSettingsDto>>, SaveSettingsHandler>();

        services.AddTransient<IRequestHandler<TestLlmConnectionCommand, Result<string>>, TestLlmConnectionHandler>();
        services.AddTransient<IRequestHandler<DraftScenarioCommand, Result<DraftedScenario>>, DraftScenarioHandler>();
        services.AddTransient<IRequestHandler<RunScenarioCommand, Result<ScenarioRunDto>>, RunScenarioHandler>();

        return services;
    }
}
