using AgentLib.Model;

namespace AgentLib.Logging;

/// <summary>日志写入失败不改变调用方的执行结果。</summary>
public static class DiagnosticLoggingExtensions
{
    /// <summary>记录诊断信息。</summary>
    public static void LogDiagnostic(this ISessionCopilotChatLogger? logger,
        string category, string message, Exception? exception = null)
    {
        try { logger?.WriteDiagnostic(category, message, exception); }
        catch { }
    }

    /// <summary>记录会话消息。</summary>
    public static void LogMessage(this ISessionCopilotChatLogger logger, CopilotChatMessage message)
    {
        try { logger.WriteMessage(message); }
        catch { }
    }
}
