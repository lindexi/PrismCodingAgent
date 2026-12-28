using AgentLib.Logging;
using AgentLib.Model;

namespace PrismCodingAgent.AvaloniaShell.Tests;

internal sealed class NullChatLogger : ICopilotChatLogger, ISessionCopilotChatLogger
{
    public ISessionCopilotChatLogger CreateSessionLogger(string logName) => this;
    public void LogMessage(Guid sessionId, CopilotChatMessage chatMessage) { }
    public void LogDiagnostic(Guid sessionId, string category, string message, Exception? exception = null) { }
    public void WriteMessage(CopilotChatMessage chatMessage) { }
    public void WriteDiagnostic(string category, string message, Exception? exception = null) { }
}
