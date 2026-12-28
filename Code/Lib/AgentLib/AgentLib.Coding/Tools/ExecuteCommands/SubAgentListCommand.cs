using System.Text.Json;
using AgentLib.Coding.SubAgents;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class SubAgentListCommand(CodingToolContext context) : ICommandHandler
{
    string ICommandHandler.Topic => "subagent";
    string ICommandHandler.Summary => "查看会话子智能体和工作项智能体。";
    string ICommandHandler.Usage => "subagent list：列出当前会话可按名称继续的子智能体，以及应用中已配置智能体的工作项（含当前项和归档项）。";

    bool ICommandHandler.CanHandle(ReadOnlySpan<string> argv) => argv is ["subagent", "list"];

    Task<string> ICommandHandler.RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory,
        CancellationToken cancellationToken)
    {
        var sessionAgents = CodingSubAgentSessions.ListNames(context.Session);
        var workTaskAgents = from task in context.Application?.WorkTasks ?? []
                             let info = task.Info
                             let agent = info.WorkTaskAgent
                             where agent is not null
                             select new { info.Id, info.DisplayName, agent.Name, agent.Description };

        return Task.FromResult(JsonSerializer.Serialize(new { SessionAgents = sessionAgents, WorkTaskAgents = workTaskAgents }));
    }
}
