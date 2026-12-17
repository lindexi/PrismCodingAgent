using AgentLib.Tools;

namespace AgentLib.Coding.Tools;

/// <summary>
/// 为 Coding Agent 提供独立的图片分析子智能体工具。
/// </summary>
public sealed class CodingImageAnalysisToolSource : ICodingWorkspaceToolSource
{
    private readonly CopilotChatManager _chatManager;

    /// <summary>
    /// 创建图片分析工具源。
    /// </summary>
    /// <param name="chatManager">用于创建独立手动发送上下文的聊天管理器。</param>
    public CodingImageAnalysisToolSource(CopilotChatManager chatManager)
    {
        ArgumentNullException.ThrowIfNull(chatManager);
        _chatManager = chatManager;
    }

    /// <inheritdoc />
    public IReadOnlyList<ToolRegistration> CreateToolRegistrations(CodingRunContext context)
    {
        if (string.IsNullOrWhiteSpace(context.WorkspacePath))
        {
            throw new ArgumentException("图片分析工具需要工作区路径。", nameof(context));
        }

        return new CodingImageAnalysisTools(_chatManager, context.WorkspacePath).AsToolRegistrations();
    }
}
