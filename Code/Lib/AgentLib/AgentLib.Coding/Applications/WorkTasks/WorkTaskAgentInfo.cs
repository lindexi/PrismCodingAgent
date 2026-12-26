namespace AgentLib.Coding.Applications.WorkTasks;

/// <summary>工作项主智能体的配置。</summary>
public sealed record WorkTaskAgentInfo
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? SystemPrompt { get; set; }
}
