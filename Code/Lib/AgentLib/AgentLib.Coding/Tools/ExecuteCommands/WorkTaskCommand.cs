using System.Text;
using AgentLib.Coding.Applications;
using AgentLib.Coding.Applications.WorkTasks;
using AgentLib.Logging;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class WorkTaskCommand(ICodingAgentApplication application, ISessionCopilotChatLogger logger) : ICommandHandler
{
    string ICommandHandler.Topic => "worktask";
    string ICommandHandler.Summary => "查看工作任务智能体，向其发送消息。";
    string ICommandHandler.Usage => """
        worktask agent list：列出工作任务智能体的名称和描述。
        worktask agent send <名称> -- <消息>：向空闲的工作任务智能体发送消息，不等待回复。多行正文请作为一个参数传入，多个参数以空格连接。
        """;

    bool ICommandHandler.CanHandle(ReadOnlySpan<string> argv) =>
        argv is ["worktask", "agent", "list"] or ["worktask", "agent", "send", ..];

    Task<string> ICommandHandler.RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory,
        CancellationToken cancellationToken) => argv.Span switch
    {
        ["worktask", "agent", "list"] => Task.FromResult(ListAgents()),
        ["worktask", "agent", "send", var name, "--", .. var body] when !string.IsNullOrWhiteSpace(name) =>
            SendAsync(name, string.Join(" ", body.ToArray()), cancellationToken),
        _ => Task.FromResult("用法：worktask agent send <名称> -- <消息>"),
    };

    private string ListAgents()
    {
        var result = new StringBuilder();
        foreach (var task in application.WorkTasks)
        {
            var agent = task.Info.WorkTaskAgent;
            if (string.IsNullOrWhiteSpace(agent?.Name)) continue;

            if (result.Length > 0) result.AppendLine().AppendLine();
            result.Append("### ").Append(agent.Name);
            if (!string.IsNullOrWhiteSpace(agent.Description))
                result.AppendLine().AppendLine().Append(agent.Description);
        }
        return result.Length == 0 ? "当前没有已配置的工作任务智能体。" : result.ToString();
    }

    private async Task<string> SendAsync(string name, string message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message)) return "请在 -- 后提供消息正文。";

        ICodingAgentWorkTask? target = null;
        foreach (var task in application.WorkTasks)
        {
            if (task.Info.WorkTaskAgent?.Name != name) continue;
            if (target is not null) return $"存在多个名为「{name}」的工作任务智能体，无法确定接收方。";
            target = task;
        }
        if (target is null) return $"未找到名为「{name}」的工作任务智能体。";
        if (target.Info.IsArchived) return $"「{name}」所属的工作任务已归档。";

        var state = await target.GetStateAsync(cancellationToken).ConfigureAwait(false);
        if (state?.Operation != CodingWorkTaskOperationState.Idle) return $"「{name}」当前无法接收消息。";

        cancellationToken.ThrowIfCancellationRequested();
        // 接收方独立运行，发送方结束或取消不应停止目标任务。
        var execution = target.SendMessageAsync([new TextContent(message)], CancellationToken.None);
        if (execution.IsCompleted) await execution.ConfigureAwait(false);
        else _ = ObserveExecutionAsync(execution, target.Info.Id, name);
        return $"已提交发往「{name}」的消息，不等待回复。";
    }

    private async Task ObserveExecutionAsync(Task execution, Guid taskId, string name)
    {
        try { await execution.ConfigureAwait(false); }
        catch (Exception error)
        {
            logger.LogDiagnostic("[WorkTaskCommand][Send]", $"WorkTaskId={taskId}; AgentName={name}", error);
        }
    }
}
