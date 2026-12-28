using AgentLib.Core;
using AgentLib.Model;
using System.Text;
using System.Threading.Channels;

namespace AgentLib.Logging;

/// <summary>按入队顺序将聊天消息和诊断信息写入会话文件。</summary>
public sealed class FileCopilotChatLogger : ICopilotChatLogger
{
    /// <summary>
    /// 初始化 <see cref="FileCopilotChatLogger"/> 的新实例。
    /// </summary>
    public FileCopilotChatLogger()
        : this
        (
            Path.Join
            (
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentLib", "CopilotChatLogs"
            )
        )
    {
    }

    /// <summary>
    /// 使用指定的日志目录初始化 <see cref="FileCopilotChatLogger"/> 的新实例。
    /// </summary>
    /// <param name="chatLogFolder">日志根目录。</param>
    public FileCopilotChatLogger(string chatLogFolder)
    {
        ArgumentHelper.ThrowIfNullOrWhiteSpace(chatLogFolder);
        ChatLogFolder = new DirectoryInfo(chatLogFolder);
        _ = WriteLogsAsync();
    }

    /// <summary>获取聊天日志根目录。</summary>
    public DirectoryInfo ChatLogFolder { get; }

    /// <inheritdoc/>
    public ISessionCopilotChatLogger CreateSessionLogger(string logName)
    {
        ArgumentHelper.ThrowIfNullOrWhiteSpace(logName);
        return new SessionLogger(this, logName);
    }

    private readonly Channel<LogEntry> _queue = Channel.CreateUnbounded<LogEntry>(new() { SingleReader = true });

    private sealed class SessionLogger(FileCopilotChatLogger logger, string logName)
        : ISessionCopilotChatLogger, ILogFilePathProvider
    {
        public Task<string?> GetLogFilePathAsync(CancellationToken cancellationToken = default) =>
            logger.FlushAsync(logName).WaitAsync(cancellationToken);

        public void WriteMessage(CopilotChatMessage message) => logger.WriteMessage(logName, message);

        public void WriteDiagnostic(string category, string message, Exception? exception = null) =>
            logger.WriteDiagnostic(logName, category, message, exception);
    }

    /// <inheritdoc/>
    public void LogMessage(Guid sessionId, CopilotChatMessage chatMessage) => WriteMessage
        (sessionId.ToString("N"), chatMessage);

    private void WriteMessage(string logName, CopilotChatMessage message)
    {
        // 消息对象会继续变化，入队前固定本次要记录的内容。
        try
        {
            var builder = new StringBuilder();
            builder.Append(message.Author).AppendLine(":");
            builder.AppendLine(message.FullContent);
            if (message.TotalUsageDetails is { } usage)
            {
                builder.AppendLine("用量:");
                AppendUsageLine(builder, "总计", usage.TotalTokenCount);
                AppendUsageLine(builder, "输入", usage.InputTokenCount);
                AppendUsageLine(builder, "输出", usage.OutputTokenCount);
                AppendUsageLine(builder, "思考", usage.ReasoningTokenCount);
                AppendUsageLine(builder, "缓存", usage.CachedInputTokenCount);
            }

            _queue.Writer.TryWrite(new(logName, message.CreatedTime, builder.ToString()));
        }
        catch
        {
            // 忽略
        }
    }

    /// <inheritdoc/>
    public void LogDiagnostic(Guid sessionId, string category, string message, Exception? exception = null) =>
        WriteDiagnostic(sessionId.ToString("N"), category, message, exception);

    private void WriteDiagnostic(string logName, string category, string message, Exception? exception)
        => _queue.Writer.TryWrite(new(logName, DateTimeOffset.Now, message, category, exception));

    /// <summary>等待此前提交的日志写入结束。</summary>
    public Task FlushAsync() => FlushAsync(string.Empty);

    private Task<string?> FlushAsync(string logName)
    {
        // 避免 SetResult 同步执行调用方的后续代码，阻塞日志队列消费。
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Writer.TryWrite(new(logName, default, string.Empty, Flush: completion));
        return completion.Task;
    }

    private async Task WriteLogsAsync()
    {
        var logFilePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var builder = new StringBuilder();
        await foreach (var entry in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (entry.Flush is { } completion)
            {
                completion.SetResult(logFilePaths.GetValueOrDefault(entry.Name));
                continue;
            }

            try
            {
                builder.Clear();
                builder.Append('[')
                    .Append(entry.Time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"))
                    .AppendLine("]");

                if (entry.Category is not null)
                {
                    builder.Append("诊断/")
                        .Append(entry.Category)
                        .AppendLine(":");
                    builder.AppendLine(entry.Text);
                    if (entry.Error is not null)
                    {
                        builder.AppendLine("异常:");
                        builder.AppendLine(entry.Error.ToString());
                    }
                }
                else
                {
                    builder.Append(entry.Text);
                }

                builder.AppendLine();
                Append(entry.Name, entry.Time, builder.ToString());
            }
            catch
            {
                // 忽略
            }
        }

        void Append(string logName, DateTimeOffset time, string text)
        {
            if (!logFilePaths.TryGetValue(logName, out var path))
            {
                var directory = ChatLogFolder.CreateSubdirectory(time.ToString("yyyyMMdd"));
                path = Path.Join(directory.FullName, $"{time:yyyyMMdd_HHmmss}_{logName}.log");
                logFilePaths[logName] = path;
            }

            File.AppendAllText(path, text, Encoding.UTF8);
        }
    }

    private static void AppendUsageLine(StringBuilder builder, string label, long? value)
    {
        if (value is null)
        {
            return;
        }

        builder.Append("- ")
            .Append(label)
            .Append(": ")
            .AppendLine(value.Value.ToString("N0"));
    }

    private readonly record struct LogEntry
    (
        string Name,
        DateTimeOffset Time,
        string Text,
        string? Category = null,
        Exception? Error = null,
        TaskCompletionSource<string?>? Flush = null
    );
}