using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Logging;
using AgentLib.Model;
using DotNetCampus.ModelContextProtocol.CompilerServices;
using DotNetCampus.ModelContextProtocol.Exceptions;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Exceptions;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.Services.Applications;

namespace PrismCodingAgent.CodingShell.Infrastructure;

internal sealed class ShellMcpTools(CodingAgentApplication agentApplication, ISessionCopilotChatLogger? logger)
{
    private CodingAgentWorkTask FindTask(Guid id) => agentApplication.Find(id)
        ?? throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.TaskNotFound, id));

    /// <summary>列出活动与已归档的工作任务。</summary>
    [McpServerTool(Name = "list_work_tasks", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpWorkTaskList> ListWorkTasksAsync(CancellationToken cancellationToken)
    {
        return OnUiAsync(null, () =>
        {
            McpWorkTask[] tasks = agentApplication.WorkTasks.Select(Snapshot).ToArray();
            return Task.FromResult(new McpWorkTaskList(tasks));
        }, cancellationToken);
    }

    /// <summary>查询工作任务及其配置；活动任务还包含当前会话和运行状态。</summary>
    [McpServerTool(Name = "get_work_task", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpWorkTask> GetWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) => OnUiAsync(taskId, () =>
    {
        return Task.FromResult(Snapshot(FindTask(taskId)));
    }, cancellationToken);

    /// <summary>创建工作任务，不切换桌面选中的任务。省略名称时使用默认名称。</summary>
    [McpServerTool(Name = "create_work_task", OpenWorld = false, Structured = true)]
    public Task<McpWorkTask> CreateWorkTaskAsync(CancellationToken cancellationToken, string? displayName = null) =>
        OnUiAsync(null, async () =>
        {
            if (displayName is not null && string.IsNullOrWhiteSpace(displayName))
                throw new McpToolUsageException("displayName cannot be blank.");
            return Snapshot(await agentApplication.CreateWorkTaskAsync(displayName));
        }, cancellationToken);

    /// <summary>重命名活动或已归档的工作任务。</summary>
    [McpServerTool(Name = "rename_work_task", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> RenameWorkTaskAsync(Guid taskId, string displayName, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            if (string.IsNullOrWhiteSpace(displayName)) throw new McpToolUsageException("displayName cannot be blank.");
            await FindTask(taskId).RenameAsync(displayName);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>归档活动工作任务。</summary>
    [McpServerTool(Name = "archive_work_task", Destructive = true, OpenWorld = false)]
    public Task<string> ArchiveWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await RequireActiveTask(taskId).ArchiveAsync();
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>恢复已归档的工作任务，不切换桌面选中的任务。</summary>
    [McpServerTool(Name = "restore_work_task", OpenWorld = false, Structured = true)]
    public Task<McpWorkTask> RestoreWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync(taskId, async () =>
        {
            var task = FindTask(taskId);
            await task.RestoreAsync();
            return Snapshot(task);
        }, cancellationToken);

    /// <summary>永久删除工作任务，可删除活动或已归档任务。</summary>
    [McpServerTool(Name = "delete_work_task", Destructive = true, OpenWorld = false)]
    public Task<string> DeleteWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await agentApplication.DeleteAsync(FindTask(taskId));
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>列出可为工作任务选择的已配置模型；不包含凭据。</summary>
    [McpServerTool(Name = "list_models", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpModelList> ListModelsAsync(CancellationToken cancellationToken)
    {
        return OnUiAsync(null, () =>
        {
            return Task.FromResult(new McpModelList(agentApplication.ModelNames.ToArray()));
        }, cancellationToken);
    }

    /// <summary>设置活动任务的工作路径。传入空字符串以清除路径。</summary>
    [McpServerTool(Name = "set_work_task_workspace", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> SetWorkTaskWorkspaceAsync(Guid taskId, string path, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await RequireActiveTask(taskId).ChangeWorkspaceAsync(path, cancellationToken);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>设置活动任务的模型。使用 list_models 返回的模型名称。</summary>
    [McpServerTool(Name = "set_work_task_model", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> SetWorkTaskModelAsync(Guid taskId, string model, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            if (!await RequireActiveTask(taskId).SelectModelAsync(model))
                throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.ModelNotFound, model));
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>设置活动任务的思考强度：default、low、medium 或 high。</summary>
    [McpServerTool(Name = "set_work_task_reasoning_effort", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> SetWorkTaskReasoningEffortAsync(Guid taskId, string effort, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            ReasoningEffort? value = effort.ToLowerInvariant() switch
            {
                "default" => null,
                "low" => ReasoningEffort.Low,
                "medium" => ReasoningEffort.Medium,
                "high" => ReasoningEffort.High,
                _ => throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.ReasoningEffortNotFound, effort)),
            };
            await RequireActiveTask(taskId).SetReasoningEffortAsync(value);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>向活动任务发送文本或本地图片；运行中按现有规则插话。可另行查询任务状态和会话输出。</summary>
    /// <param name="taskId">工作任务 ID。</param>
    /// <param name="cancellationToken">调用取消令牌。</param>
    /// <param name="text">消息文本。</param>
    /// <param name="imagePaths">PrismCodingAgent 所在机器上的图片文件绝对路径。</param>
    [McpServerTool(Name = "send_work_task_message", Destructive = true)]
    public Task<string> SendWorkTaskMessageAsync(Guid taskId, CancellationToken cancellationToken,
        string? text = null, string[]? imagePaths = null) => OnUiAsync<string>(taskId, async () =>
    {
        var contents = new List<AIContent>();
        if (text is not null) contents.Add(new TextContent(text));

        foreach (string path in imagePaths ?? [])
        {
            if (path is null || !Path.IsPathFullyQualified(path))
            {
                throw new McpToolUsageException(Lang.Format(Lang.Current.Chat.Image.Unsupported, path));
            }

            DataContent image;
            try
            {
                image = await DataContent.LoadFromAsync(path, cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw new McpToolUsageException(Lang.Format(Lang.Current.Chat.Image.AttachFailed, path, exception.Message), exception);
            }

            if (image.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
            {
                throw new McpToolUsageException(Lang.Format(Lang.Current.Chat.Image.Unsupported, path));
            }

            contents.Add(image);
        }
        if (contents.Count == 0) throw new McpToolUsageException("Provide text or imagePaths.");
        await RequireActiveTask(taskId).SubmitAsync(contents, cancellationToken);
        return Lang.Current.Mcp.OperationCompleted;
    }, cancellationToken);

    /// <summary>读取活动任务当前会话中按顺序排列的消息文本，包括已流式输出的文本。</summary>
    [McpServerTool(Name = "get_work_task_messages", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpSessionMessages> GetWorkTaskMessagesAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync(taskId, async () =>
        {
            var (sessionId, messages) = await RequireActiveTask(taskId).GetCurrentMessagesAsync(cancellationToken);
            return new McpSessionMessages(sessionId, messages.Select(message =>
                new McpSessionMessage(message.Role.Value, message.Content)).ToArray());
        }, cancellationToken);

    private CodingAgentWorkTask RequireActiveTask(Guid taskId) => FindTask(taskId) is { Runtime: not null } task
        ? task : throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.TaskNotActive, taskId));

    private static McpWorkTask Snapshot(CodingAgentWorkTask task)
    {
        var info = task.EffectiveInfo;
        var state = task.State;
        return new McpWorkTask(info.Id, info.DisplayName, info.IsArchived, info.WorkspacePath, info.ModelReference,
            info.ReasoningEffort?.ToString().ToLowerInvariant(), state is null ? null : new McpWorkTaskState(state.SessionId,
                state.Operation is CodingWorkTaskOperationState.Running or CodingWorkTaskOperationState.LoopRunning,
                state.Operation is CodingWorkTaskOperationState.Compressing or CodingWorkTaskOperationState.LoopCompressing,
                state.Operation is CodingWorkTaskOperationState.Finalizing or CodingWorkTaskOperationState.LoopFinalizing));
    }

    private async Task<T> OnUiAsync<T>(Guid? taskId, Func<Task<T>> action, CancellationToken cancellationToken,
        [CallerMemberName] string operation = "")
    {
        try
        {
            return await agentApplication.InvokeAsync(action, cancellationToken);
        }
        catch (Exception exception) when (exception is not (McpToolException or OperationCanceledException))
        {
            logger.LogDiagnostic("[ShellMcp][Tool]", $"Operation={operation}; WorkTaskId={taskId}", exception);
            if (exception is WorkTaskStateException) throw new McpToolUsageException(exception.Message, exception);
            if (exception is SessionSaveException) throw new McpToolException(Lang.Current.Failure.SessionSave, exception);
            throw new McpToolException(Lang.Format(Lang.Current.Common.OperationFailed, operation), exception);
        }
    }
}
