using System.Text.Json;
using AgentLib.Coding.SubAgents;
using AgentLib.Model;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class SubAgentListCommand(CopilotChatSession session) : ICommandHandler
{
    string ICommandHandler.Topic => "subagent";
    string ICommandHandler.Summary => "查看当前会话的具名子智能体。";
    string ICommandHandler.Usage => "subagent list：列出可按名称继续的子智能体。";

    bool ICommandHandler.CanHandle(ReadOnlySpan<string> argv) => argv is ["subagent", "list"];

    Task<string> ICommandHandler.RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory,
        CancellationToken cancellationToken) =>
        Task.FromResult(JsonSerializer.Serialize(CodingSubAgentSessions.ListNames(session)));
}
