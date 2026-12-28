using AgentLib.Logging;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace AgentLib.Tests.Logging;

[TestClass]
public sealed class SessionCopilotChatLoggerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LogMessage_WhenBoundToSession_WritesToThatSession()
    {
        string path = CreateLogPath();
        await using var logger = new FileCopilotChatLogger(path);
        Guid sessionId = Guid.NewGuid();
        ISessionCopilotChatLogger sessionLogger = logger.CreateSessionLogger(sessionId.ToString("N"));

        sessionLogger.LogMessage(new CopilotChatMessage(ChatRole.User, "Session message"));
        await logger.FlushAsync();

        string content = await ReadSessionLogAsync(path, sessionId);
        StringAssert.Contains(content, "Session message");
    }

    [TestMethod]
    [DataRow("Main_12345")]
    [DataRow("My log (startup)")]
    public async Task NamedLogger_WritesToFileWithThatName(string logName)
    {
        string path = CreateLogPath();
        var logger = new FileCopilotChatLogger(path);
        logger.CreateSessionLogger(logName).LogDiagnostic("Startup", "Application starting");
        await logger.DisposeAsync();

        string file = Directory.EnumerateFiles(path, "*.log", SearchOption.AllDirectories).Single();
        StringAssert.EndsWith(Path.GetFileName(file), $"_{logName}.log");
        StringAssert.StartsWith(await File.ReadAllTextAsync(file), "[");
    }

    [TestMethod]
    public async Task NamedLogger_WhenNoPathHasBeenSelected_ReturnsNullAsync()
    {
        await using var files = new FileCopilotChatLogger(CreateLogPath());
        var logger = files.CreateSessionLogger("Main_12345");

        Assert.IsNull(await ((ILogFilePathProvider)logger).GetLogFilePathAsync());
    }

    [TestMethod]
    public async Task NamedLogger_WhenAnotherLoggerWithSameNameWrites_ExposesTheSameFileAsync()
    {
        string path = CreateLogPath();
        await using var logger = new FileCopilotChatLogger(path);
        var reader = (ILogFilePathProvider)logger.CreateSessionLogger("Main_12345");

        logger.CreateSessionLogger("main_12345").LogDiagnostic("Startup", "Application starting");
        await logger.FlushAsync();

        Assert.AreEqual(Directory.EnumerateFiles(path, "*.log", SearchOption.AllDirectories).Single(),
            await reader.GetLogFilePathAsync());
    }

    [TestMethod]
    public async Task LogDiagnostic_WhenCalled_PreservesOriginalException()
    {
        string path = CreateLogPath();
        Guid sessionId = Guid.NewGuid();
        await using var files = new FileCopilotChatLogger(path);
        ISessionCopilotChatLogger logger = files.CreateSessionLogger(sessionId.ToString("N"));
        var exception = new InvalidOperationException("Operation failed", new IOException("Read failed"));

        logger.LogDiagnostic("Streaming", "[Streaming][MoveNext] Failed.", exception);
        await ((ILogFilePathProvider)logger).GetLogFilePathAsync();

        string content = await ReadSessionLogAsync(path, sessionId);
        StringAssert.Contains(content, exception.ToString());
        StringAssert.Contains(content, "[Streaming][MoveNext] Failed.");
    }

    [TestMethod]
    public async Task SessionAndDirectLogging_WhenUsedConcurrently_AppendToSameFile()
    {
        string path = CreateLogPath();
        await using var logger = new FileCopilotChatLogger(path);
        Guid sessionId = Guid.NewGuid();
        ISessionCopilotChatLogger sessionLogger = logger.CreateSessionLogger(sessionId.ToString("N"));

        Parallel.Invoke(
            () => logger.LogMessage(sessionId, new CopilotChatMessage(ChatRole.User, "Direct message")),
            () => sessionLogger.LogDiagnostic("Streaming", "Bound diagnostic"));
        await logger.FlushAsync();

        string content = await ReadSessionLogAsync(path, sessionId);
        StringAssert.Contains(content, "Direct message");
        StringAssert.Contains(content, "Bound diagnostic");
    }

    [TestMethod]
    public async Task SessionLoggers_WhenBoundToDifferentSessions_KeepMessagesSeparate()
    {
        string path = CreateLogPath();
        await using var logger = new FileCopilotChatLogger(path);
        Guid firstId = Guid.NewGuid();
        Guid secondId = Guid.NewGuid();
        ISessionCopilotChatLogger first = logger.CreateSessionLogger(firstId.ToString("N"));
        ISessionCopilotChatLogger second = logger.CreateSessionLogger(secondId.ToString("N"));

        first.LogMessage(new CopilotChatMessage(ChatRole.User, "First message"));
        second.LogMessage(new CopilotChatMessage(ChatRole.User, "Second message"));
        await logger.FlushAsync();

        string firstContent = await ReadSessionLogAsync(path, firstId);
        string secondContent = await ReadSessionLogAsync(path, secondId);
        Assert.IsFalse(firstContent.Contains("Second message") || secondContent.Contains("First message"));
    }

    [TestMethod]
    public async Task SessionLogger_WhenCreatedWithFileLogger_WritesUsingOwnSessionId()
    {
        string path = CreateLogPath();
        Guid sessionId = Guid.NewGuid();
        await using var logger = new FileCopilotChatLogger(path);
        var session = new CopilotChatSession(new AgentLib.Logging.Sessions.FileSessionStorage(path), sessionId, DateTimeOffset.Now, logger);

        session.Logger.LogDiagnostic("Run", "Root diagnostic");
        await ((ILogFilePathProvider)session.Logger).GetLogFilePathAsync();

        string content = await ReadSessionLogAsync(path, sessionId);
        StringAssert.Contains(content, "Root diagnostic");
    }

    [TestMethod]
    public async Task ChildSessionLogger_WhenUsed_WritesToParentLog()
    {
        string path = CreateLogPath();
        await using var logger = new FileCopilotChatLogger(path);
        var parent = new CopilotChatSession(new AgentLib.Logging.Sessions.FileSessionStorage(path), Guid.NewGuid(), DateTimeOffset.Now, logger);
        CopilotChatSession child = parent.CreateSubSession();

        child.Logger.LogDiagnostic("Run", "Child diagnostic");
        await ((ILogFilePathProvider)child.Logger).GetLogFilePathAsync();

        string content = await ReadSessionLogAsync(path, parent.SessionId);
        StringAssert.Contains(content, "Child diagnostic");
    }

    [TestMethod]
    public async Task ManagerCreatedSessionLogger_WhenUsed_WritesToConfiguredLog()
    {
        string path = CreateLogPath();
        var store = new AgentLib.Logging.Sessions.FileCopilotChatSessionStore(path);
        await using var logger = new FileCopilotChatLogger(path);
        var manager = new CopilotChatManager(logger, store);

        manager.SelectedSession.Logger.LogDiagnostic("Run", "Manager diagnostic");
        await ((ILogFilePathProvider)manager.SelectedSession.Logger).GetLogFilePathAsync();

        string content = await ReadSessionLogAsync(path, manager.SelectedSession.SessionId);
        StringAssert.Contains(content, "Manager diagnostic");
    }

    [TestMethod]
    public async Task BranchedSessionLogger_WhenUsed_WritesToBranchLog()
    {
        string path = CreateLogPath();
        var store = new AgentLib.Logging.Sessions.FileCopilotChatSessionStore(path);
        await using var logger = new FileCopilotChatLogger(path);
        var manager = new CopilotChatManager(logger, store);
        var message = new CopilotChatMessage(ChatRole.User, "Branch point");
        await manager.SelectedSession.AddMessageAsync(message);
        manager.CreateSessionFromMessage(message);

        manager.SelectedSession.Logger.LogDiagnostic("Run", "Branch diagnostic");
        await ((ILogFilePathProvider)manager.SelectedSession.Logger).GetLogFilePathAsync();

        string content = await ReadSessionLogAsync(path, manager.SelectedSession.SessionId);
        StringAssert.Contains(content, "Branch diagnostic");
    }

    private string CreateLogPath()
    {
        string path = Path.Combine(Path.GetTempPath(), "AgentLib.Tests", Guid.NewGuid().ToString("N"));
        TestContext.WriteLine(path);
        return path;
    }

    private static async Task<string> ReadSessionLogAsync(string path, Guid sessionId)
    {
        var file = Directory.GetFiles(path, $"*_{sessionId:N}.log", SearchOption.AllDirectories).Single();
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }
}
