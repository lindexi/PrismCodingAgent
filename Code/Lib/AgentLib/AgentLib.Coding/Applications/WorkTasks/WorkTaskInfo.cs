using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Applications.WorkTasks;

/// <summary>工作任务项的持久化信息。旧数据缺失的标识由宿主加载时补齐。</summary>
public sealed record WorkTaskInfo
{
    public Guid Id { get; init; }
    public required string DisplayName { get; init; }
    public string? WorkspacePath { get; init; }
    public string? ModelReference { get; init; }
    public ReasoningEffort? ReasoningEffort { get; init; }
    public bool IsArchived { get; init; }
    public Guid? LastSessionId { get; init; }
    public WorkTaskAgentInfo? WorkTaskAgent { get; init; }
}
