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
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Infrastructure;

internal sealed class ShellMcpTools(MainViewModel shell, IMainThreadDispatcher dispatcher,
    ISessionCopilotChatLogger? logger)
{
    /// <summary>列出活动与已归档的工作任务。</summary>
    [McpServerTool(Name = "list_work_tasks", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpWorkTaskList> ListWorkTasksAsync(CancellationToken cancellationToken)
    {
        return OnUiAsync(null, () =>
        {
            var activeTasks = shell.WorkTasks.Select(SnapshotActive);
            var archivedTasks = shell.ArchivedWorkTasks.Select(item => SnapshotArchived(item.Record));
            McpWorkTask[] tasks = [.. activeTasks, .. archivedTasks];
            return Task.FromResult(new McpWorkTaskList(tasks));
        }, cancellationToken);
    }

    /// <summary>查询工作任务及其配置；活动任务还包含当前会话和运行状态。</summary>
    [McpServerTool(Name = "get_work_task", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpWorkTask> GetWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) => OnUiAsync(taskId, () =>
    {
        if (shell.FindActiveWorkTask(taskId) is { } active)
        {
            return Task.FromResult(SnapshotActive(active));
        }

        var archived = shell.ArchivedWorkTasks.FirstOrDefault(item => item.Id == taskId)
            ?? throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.TaskNotFound, taskId));
        return Task.FromResult(SnapshotArchived(archived.Record));
    }, cancellationToken);

    /// <summary>创建工作任务，不切换桌面选中的任务。省略名称时使用默认名称。</summary>
    [McpServerTool(Name = "create_work_task", OpenWorld = false, Structured = true)]
    public Task<McpWorkTask> CreateWorkTaskAsync(CancellationToken cancellationToken, string? displayName = null) =>
        OnUiAsync(null, async () =>
        {
            WorkTaskItemViewModel task = await shell.CreateWorkTaskAsync(displayName);
            return SnapshotActive(task);
        }, cancellationToken);

    /// <summary>重命名活动或已归档的工作任务。</summary>
    [McpServerTool(Name = "rename_work_task", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> RenameWorkTaskAsync(Guid taskId, string displayName, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await shell.RenameWorkTaskAsync(taskId, displayName);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>归档活动工作任务。</summary>
    [McpServerTool(Name = "archive_work_task", Destructive = true, OpenWorld = false)]
    public Task<string> ArchiveWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await shell.ArchiveWorkTaskAsync(taskId);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>恢复已归档的工作任务，不切换桌面选中的任务。</summary>
    [McpServerTool(Name = "restore_work_task", OpenWorld = false, Structured = true)]
    public Task<McpWorkTask> RestoreWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync(taskId, async () =>
        {
            WorkTaskItemViewModel task = await shell.RestoreWorkTaskAsync(taskId);
            return SnapshotActive(task);
        }, cancellationToken);

    /// <summary>永久删除工作任务，可删除活动或已归档任务。</summary>
    [McpServerTool(Name = "delete_work_task", Destructive = true, OpenWorld = false)]
    public Task<string> DeleteWorkTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await shell.DeleteWorkTaskAsync(taskId);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>列出可为工作任务选择的已配置模型；不包含凭据。</summary>
    [McpServerTool(Name = "list_models", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpModelList> ListModelsAsync(CancellationToken cancellationToken)
    {
        return OnUiAsync(null, () =>
        {
            var availableModels = shell.WorkTasks.SelectMany(task => task.Chat.AvailableModels);
            var modelNames = availableModels.Select(model => model.DisplayName).Distinct(StringComparer.Ordinal);
            return Task.FromResult(new McpModelList(modelNames.ToArray()));
        }, cancellationToken);
    }

    /// <summary>设置活动任务的工作路径。传入空字符串以清除路径。</summary>
    [McpServerTool(Name = "set_work_task_workspace", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> SetWorkTaskWorkspaceAsync(Guid taskId, string path, CancellationToken cancellationToken) =>
        OnUiAsync<string>(taskId, async () =>
        {
            await RequireActiveTask(taskId).Chat.ChangeWorkspaceAsync(path, cancellationToken);
            return Lang.Current.Mcp.OperationCompleted;
        }, cancellationToken);

    /// <summary>设置活动任务的模型。使用 list_models 返回的模型名称。</summary>
    [McpServerTool(Name = "set_work_task_model", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> SetWorkTaskModelAsync(Guid taskId, string model, CancellationToken cancellationToken) =>
        OnUiAsync(taskId, () =>
        {
            ChatViewModel chat = RequireActiveTask(taskId).Chat;
            chat.SelectedModel = chat.AvailableModels.FirstOrDefault(option => option.DisplayName == model)
                ?? throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.ModelNotFound, model));
            return Task.FromResult<string>(Lang.Current.Mcp.OperationCompleted);
        }, cancellationToken);

    /// <summary>设置活动任务的思考强度：default、low、medium 或 high。</summary>
    [McpServerTool(Name = "set_work_task_reasoning_effort", Destructive = true, Idempotent = true, OpenWorld = false)]
    public Task<string> SetWorkTaskReasoningEffortAsync(Guid taskId, string effort, CancellationToken cancellationToken) =>
        OnUiAsync(taskId, () =>
        {
            ChatViewModel chat = RequireActiveTask(taskId).Chat;
            chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.FirstOrDefault(option =>
                string.Equals(option.Value?.ToString() ?? "default", effort, StringComparison.OrdinalIgnoreCase))
                ?? throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.ReasoningEffortNotFound, effort));
            return Task.FromResult<string>(Lang.Current.Mcp.OperationCompleted);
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
        var task = RequireActiveTask(taskId);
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
        await task.RestorePendingSessionAsync();
        await task.Chat.SendMessageAsync(contents, cancellationToken);
        return Lang.Current.Mcp.OperationCompleted;
    }, cancellationToken);

    /// <summary>读取活动任务当前会话中按顺序排列的消息文本，包括已流式输出的文本。</summary>
    [McpServerTool(Name = "get_work_task_messages", ReadOnly = true, OpenWorld = false, Structured = true)]
    public Task<McpSessionMessages> GetWorkTaskMessagesAsync(Guid taskId, CancellationToken cancellationToken) =>
        OnUiAsync(taskId, async () =>
        {
            var task = RequireActiveTask(taskId);
            await task.RestorePendingSessionAsync();
            var session = task.Runtime!.ChatManager.SelectedSession;
            var messages = session.Entries.OfType<CopilotChatMessage>()
                .Select(message => new McpSessionMessage(message.Role.Value, message.Content))
                .ToArray();
            return new McpSessionMessages(session.SessionId, messages);
        }, cancellationToken);

    private WorkTaskItemViewModel RequireActiveTask(Guid taskId) => shell.FindActiveWorkTask(taskId)
        ?? throw new McpToolUsageException(Lang.Format(Lang.Current.Mcp.TaskNotActive, taskId));

    private static McpWorkTask SnapshotArchived(WorkTaskRecord record) =>
        new(record.Id, record.DisplayName, true, record.WorkspacePath, record.ModelReference,
            record.ReasoningEffort?.ToString().ToLowerInvariant(), null);

    private static McpWorkTask SnapshotActive(WorkTaskItemViewModel task)
    {
        ChatViewModel chat = task.Chat;
        var controller = task.Runtime!.Controller;
        return new McpWorkTask(task.Id, task.DisplayName, false, chat.NextRunWorkspacePath,
            chat.SelectedModel?.DisplayName, chat.RunOptions.ReasoningEffort?.ToString().ToLowerInvariant(),
            new McpWorkTaskState(task.LastSessionId, controller.IsRunActive,
                controller.IsCompressionActive, controller.IsFinalizing));
    }

    private async Task<T> OnUiAsync<T>(Guid? taskId, Func<Task<T>> action, CancellationToken cancellationToken,
        [CallerMemberName] string operation = "")
    {
        try
        {
            return await dispatcher.InvokeAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return action();
            });
        }
        catch (Exception exception) when (exception is not McpToolUsageException &&
                                          !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            await logger.TryLogDiagnosticAsync("[ShellMcp][Tool]", $"Operation={operation}; TaskId={taskId}", exception);
            throw;
        }
    }
}
