using AgentLib.Coding.Applications;
using AgentLib.Coding.Settings;
using AgentLib.Model;

namespace AgentLib.Coding.Tools;

/// <summary>提供本轮编程工具使用的会话、工作区与生效设置。</summary>
public sealed record CodingToolContext
{
    /// <summary>宿主提供的应用程序入口；独立运行时可为空。</summary>
    public ICodingAgentApplication? Application { get; init; }

    /// <summary>本轮运行实际所属的会话。</summary>
    public required CopilotChatSession Session { get; init; }

    /// <summary>本轮使用的工作区；未选择工作区时为空。</summary>
    public string? WorkspacePath { get; init; }

    /// <summary>本轮使用的聊天运行选项。</summary>
    public CodingChatRunOptions Options { get; init; } = CodingChatRunOptions.Default;

    /// <summary>宿主在本轮开始时提供的生效全局设置。</summary>
    public CodingChatShellSettings? Settings { get; init; }

    /// <summary>宿主管理的共享 HTTP 客户端；工具不得修改或释放它。</summary>
    public HttpClient? HttpClient { get; init; }
}
