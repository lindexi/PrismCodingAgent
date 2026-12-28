using System.Text;
using AgentLib.Coding.Applications;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class WorkTaskCommand(ICodingAgentApplication application) : ICommandHandler
{
    string ICommandHandler.Topic => "worktask";
    string ICommandHandler.Summary => "查看工作任务智能体。";
    string ICommandHandler.Usage => "worktask agent list：列出工作任务智能体的名称和描述。";

    bool ICommandHandler.CanHandle(ReadOnlySpan<string> argv) => argv is ["worktask", "agent", "list"];

    Task<string> ICommandHandler.RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory,
        CancellationToken cancellationToken)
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
        return Task.FromResult(result.Length == 0 ? "当前没有已配置的工作任务智能体。" : result.ToString());
    }
}
