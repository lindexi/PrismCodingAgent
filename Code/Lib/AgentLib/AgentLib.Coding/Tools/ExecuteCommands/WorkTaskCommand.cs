using System.Text;
using AgentLib.Coding.Applications;
using AgentLib.Coding.Applications.WorkTasks;
using AgentLib.Logging;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class WorkTaskCommand(ICodingAgentApplication application, CopilotChatSession session) : ICommandHandler
{
    string ICommandHandler.Topic => "worktask";
    string ICommandHandler.Summary => "查看工作任务智能体，向其发送消息。";
    string ICommandHandler.Usage => """
        worktask agent list：列出工作任务智能体的名称和描述。
        worktask agent send <名称> -- <消息>：向工作任务智能体发送消息，运行中可插话，不等待回复。多行正文请作为一个参数传入，多个参数以空格连接。
        需要反馈结果或补充信息时，可用同一命令向消息中的发送者名称回复。无需回复单纯的确认消息。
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

    private static string? GetAgentName(WorkTaskInfo info)
    {
        var agent = info.WorkTaskAgent;
        if (!string.IsNullOrWhiteSpace(agent?.Name)) return agent.Name;
        return string.IsNullOrWhiteSpace(agent?.SystemPrompt) ? null : info.DisplayName;
    }

    private string ListAgents()
    {
        var result = new StringBuilder();
        foreach (var task in application.WorkTasks)
        {
            var info = task.Info;
            var agent = info.WorkTaskAgent;
            if (string.IsNullOrWhiteSpace(agent?.SystemPrompt)) continue;

            if (result.Length > 0) result.AppendLine().AppendLine();
            result.Append("### ").Append(GetAgentName(info));
            if (!string.IsNullOrWhiteSpace(agent.Description))
                result.AppendLine().AppendLine().Append(agent.Description);
        }
        return result.Length == 0 ? "当前没有已配置的工作任务智能体。" : result.ToString();
    }

    private async Task<string> SendAsync(string name, string message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message)) return "请在 -- 后提供消息正文。";

        string? senderName = null;
        ICodingAgentWorkTask? target = null;
        foreach (var task in application.WorkTasks)
        {
            var info = task.Info;
            var agentName = GetAgentName(info);
            if (info.Id == session.WorkTaskId) senderName = agentName;
            if (agentName != name) continue;
            if (target is not null) return $"存在多个名为「{name}」的工作任务智能体，无法确定接收方。";
            target = task;
        }
        if (target is null) return $"未找到名为「{name}」的工作任务智能体。";
        if (target.Info.IsArchived) return $"「{name}」所属的工作任务已归档。";

        var content = message;
        if (!string.IsNullOrWhiteSpace(senderName))
        {
            content = $"""
                工作任务智能体「{senderName}」发来消息：

                {message}

                ---

                如需回信，请使用 `ExecuteCommand` 的 `worktask agent send "{senderName}" -- 消息正文` 向对方回信，直接回答不会送达对方
                """;
        }

        cancellationToken.ThrowIfCancellationRequested();
        // 接收方独立运行，发送方结束或取消不应停止目标任务。
        var execution = target.SendMessageAsync([new TextContent(content)], CancellationToken.None);
        if (execution.IsCompleted) await execution.ConfigureAwait(false);
        else _ = ObserveExecutionAsync(execution, target.Info.Id, name);
        return $"已提交发往「{name}」的消息，不等待回复。";
    }

    private async Task ObserveExecutionAsync(Task execution, Guid taskId, string name)
    {
        try { await execution.ConfigureAwait(false); }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[WorkTaskCommand][Send]", $"WorkTaskId={taskId}; AgentName={name}", error);
        }
    }
}
