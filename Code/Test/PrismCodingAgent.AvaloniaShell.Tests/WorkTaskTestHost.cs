using AgentLib;
using AgentLib.Coding;
using AgentLib.Coding.Responses;
using AgentLib.Logging;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Services.Workspace;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

internal static class WorkTaskTestHost
{
    internal static Task<CodingAgentApplication> OpenAsync(CodingChatRoomPaths paths) =>
        CodingAgentApplication.OpenAsync(paths, new Dispatcher());

    internal static async Task<CodingAgentApplication> OpenAsync(params string[] names)
    {
        var paths = CodingChatRoomPaths.Create(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        var records = names.Select(name => new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = name }).ToArray();
        await new WorkTaskStore(paths).SaveAsync(records);
        return await CodingAgentApplication.OpenAsync(paths, new Dispatcher());
    }

    internal static async Task<CodingAgentApplication> OpenChatAsync(CopilotChatManager manager,
        ICodingChatSessionStore store, ICodingChatRunner? runner = null, CodingWorkspaceController? workspace = null,
        ICodingChatRunner? responsesRunner = null)
    {
        var paths = CodingChatRoomPaths.Create(Directory.CreateTempSubdirectory().FullName);
        var dispatcher = new Dispatcher();
        await new WorkTaskStore(paths).SaveAsync([new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = "current-task" }]);
        // 注入的聊天依赖只属于初始工作项，新增和恢复的任务使用独立运行时。
        bool initialTask = true;
        return await CodingAgentApplication.OpenAsync(paths, dispatcher, settings =>
        {
            if (!initialTask) return CodingWorkTaskRuntime.CreateAsync(paths, dispatcher, sharedSettings: settings);
            initialTask = false;
            var agent = new CodingAgent();
            return Task.FromResult(new CodingWorkTaskRuntime(paths, settings, new FileCopilotChatLogger(paths.LogDirectory),
                manager, agent, workspace ?? new CodingWorkspaceController(dispatcher), store,
                runner ?? new CodingAgentChatRunner(manager, agent),
                () => responsesRunner ?? new ResponsesCodingChatRunner(manager, new ResponsesCodingAgent(agent, null))));
        });
    }

    internal static async Task<MainViewModel> CreateShellAsync(params string[] names)
    {
        var app = await OpenAsync(names);
        return MainViewModel.Create(app, new AbilityCatalog(app.Paths.AbilitiesDirectory));
    }

    private sealed class Dispatcher : IMainThreadDispatcher
    {
        public Task InvokeAsync(Func<Task> action) => action();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action) => action();
        public bool CheckAccess() => true;
    }
}
