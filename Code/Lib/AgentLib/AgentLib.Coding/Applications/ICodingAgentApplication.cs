using AgentLib.Coding.Applications.WorkTasks;

namespace AgentLib.Coding.Applications;

/// <summary>编程智能体可访问的宿主应用。</summary>
public interface ICodingAgentApplication
{
    /// <summary>取得包含归档任务的已提交目录快照。</summary>
    IReadOnlyList<ICodingAgentWorkTask> WorkTasks { get; }
}
