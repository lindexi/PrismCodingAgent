using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Applications.WorkTasks;

/// <summary>工作任务项的已保存信息和按任务身份执行的操作。</summary>
public interface ICodingAgentWorkTask
{
    WorkTaskInfo Info { get; }

    /// <summary>获取实际运行状态；归档任务没有运行时。</summary>
    Task<WorkTaskState?> GetStateAsync(CancellationToken cancellationToken = default);

    /// <summary>读取此任务的会话摘要。</summary>
    Task<IReadOnlyList<CopilotChatSessionSummary>> GetSessionsAsync(CancellationToken cancellationToken = default);

    /// <summary>读取指定会话的消息，不切换当前会话。</summary>
    Task<IReadOnlyList<CopilotChatMessage>> GetMessagesAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>向当前会话发送消息。空闲时等待新一轮执行结束，运行中仅等待插话提交。</summary>
    Task SendMessageAsync(IReadOnlyList<AIContent> contents, CancellationToken cancellationToken = default);
}