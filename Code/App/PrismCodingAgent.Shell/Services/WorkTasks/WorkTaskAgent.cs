namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

/// <summary>工作任务项的智能体配置。</summary>
public sealed record WorkTaskAgent
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? SystemPrompt { get; set; }
}
