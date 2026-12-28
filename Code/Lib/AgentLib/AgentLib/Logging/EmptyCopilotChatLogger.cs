using AgentLib.Model;

namespace AgentLib.Logging;

class EmptyCopilotChatLogger : ICopilotChatLogger
{
    public ISessionCopilotChatLogger CreateSessionLogger(string logName) => new SessionLogger();

    private sealed class SessionLogger : ISessionCopilotChatLogger
    {
        public void WriteMessage(CopilotChatMessage chatMessage) { }

        public void WriteDiagnostic(string category, string message, Exception? exception = null) { }
    }

    public void LogMessage(Guid sessionId, CopilotChatMessage chatMessage) { }

    public void LogDiagnostic(Guid sessionId, string category, string message, Exception? exception = null) { }
}