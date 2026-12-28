using AgentLib.Core;
using AgentLib.Model;
using System.Text;
using System.Threading.Channels;

namespace AgentLib.Logging;

/// <summary>按入队顺序将聊天消息和诊断信息写入会话文件。</summary>
public sealed class FileCopilotChatLogger : ICopilotChatLogger, IAsyncDisposable
{
    private readonly Channel<LogEntry> _queue = Channel.CreateUnbounded<LogEntry>(new() { SingleReader = true });
    private readonly Task _writerTask;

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
    /// <param name="chatLogFolder">日志根目录，日志文件按日期分目录存放。</param>
    public FileCopilotChatLogger(string chatLogFolder)
    {
        ArgumentHelper.ThrowIfNullOrWhiteSpace(chatLogFolder);
        ChatLogFolder = new DirectoryInfo(chatLogFolder);
        _writerTask = WriteLogsAsync();
    }

    /// <summary>获取聊天日志根目录。</summary>
    public DirectoryInfo ChatLogFolder { get; }

    /// <inheritdoc/>
    public ISessionCopilotChatLogger CreateSessionLogger(string logName)
    {
        ArgumentHelper.ThrowIfNullOrWhiteSpace(logName);
        return new SessionLogger(this, logName);
    }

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
            TokenUsage? usage = message.TotalUsageDetails is { } tokens
                ? new TokenUsage
                (
                    tokens.TotalTokenCount, tokens.InputTokenCount, tokens.OutputTokenCount,
                    tokens.ReasoningTokenCount, tokens.CachedInputTokenCount
                )
                : null;
            _queue.Writer.TryWrite
                (new(logName, message.CreatedTime, message.FullContent, Author: message.Author, Usage: usage));
        }
        catch
        {
            // 日志失败不影响聊天。
        }
    }

    /// <inheritdoc/>
    public void LogDiagnostic(Guid sessionId, string category, string message, Exception? exception = null) =>
        WriteDiagnostic(sessionId.ToString("N"), category, message, exception);

    private void WriteDiagnostic(string logName, string category, string message, Exception? exception)
        => _queue.Writer.TryWrite(new(logName, DateTimeOffset.Now, message, category, exception));

    /// <summary>将此前提交的日志刷新到文件，保持文件打开。</summary>
    public Task FlushAsync() => FlushAsync(string.Empty);

    private Task<string?> FlushAsync(string logName)
    {
        // 避免 SetResult 同步执行调用方的后续代码，阻塞日志队列消费。
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        return _queue.Writer.TryWrite(new(logName, default, string.Empty, Flush: completion))
            ? completion.Task
            : Task.FromResult<string?>(null);
    }

    /// <summary>写完已提交的日志并关闭所有日志文件。</summary>
    public ValueTask DisposeAsync()
    {
        _queue.Writer.TryComplete();
        return new ValueTask(_writerTask);
    }

    private async Task WriteLogsAsync()
    {
        var writers = new Dictionary<string, (string Path, StreamWriter Writer)>(StringComparer.OrdinalIgnoreCase);
        await foreach (var entry in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (entry.Flush is { } completion)
            {
                string? path = null;
                if (entry.Name.Length == 0)
                {
                    foreach (var file in writers.Values)
                    {
                        await FlushWriterAsync(file.Writer).ConfigureAwait(false);
                    }
                }
                else if (writers.TryGetValue(entry.Name, out var target))
                {
                    await FlushWriterAsync(target.Writer).ConfigureAwait(false);
                    path = target.Path;
                }

                completion.SetResult(path);
                continue;
            }

            try
            {
                if (!writers.TryGetValue(entry.Name, out var file))
                {
                    var directory = ChatLogFolder.CreateSubdirectory(entry.Time.ToString("yyyyMMdd"));
                    var path = Path.Join(directory.FullName, $"{entry.Time:yyyyMMdd_HHmmss}_{entry.Name}.log");
                    var writer = new StreamWriter
                    (
                        path, Encoding.UTF8, new FileStreamOptions
                        {
                            Mode = FileMode.Append,
                            Access = FileAccess.Write,
                            Share = FileShare.Read,
                            Options = FileOptions.Asynchronous,
                        }
                    );
                    file = (path, writer);
                    writers.Add(entry.Name, file);
                }

                WriteEntry(file.Writer, entry);
            }
            catch
            {
                // 单条日志失败后继续消费队列。
            }
        }

        foreach (var file in writers.Values)
        {
            try
            {
                await file.Writer.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // 忽略
            }
        }

        static async Task FlushWriterAsync(StreamWriter writer)
        {
            try
            {
                await writer.FlushAsync().ConfigureAwait(false);
            }
            catch
            {
                // 忽略
            }
        }
    }

    private static void WriteEntry(StreamWriter writer, LogEntry entry)
    {
        writer.Write('[');
        writer.Write(entry.Time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"));
        writer.WriteLine(']');
        if (entry.Category is not null)
        {
            writer.Write("诊断/");
        }

        writer.Write(entry.Category ?? entry.Author);
        writer.WriteLine(":");
        writer.WriteLine(entry.Text);
        if (entry.Error is not null)
        {
            writer.WriteLine("异常:");
            writer.WriteLine(entry.Error);
        }

        if (entry.Usage is { } usage)
        {
            writer.WriteLine("用量:");
            WriteUsageLine(writer, "总计", usage.Total);
            WriteUsageLine(writer, "输入", usage.Input);
            WriteUsageLine(writer, "输出", usage.Output);
            WriteUsageLine(writer, "思考", usage.Reasoning);
            WriteUsageLine(writer, "缓存", usage.Cached);
        }

        writer.WriteLine();
    }

    private static void WriteUsageLine(StreamWriter writer, string label, long? value)
    {
        if (value is null)
        {
            return;
        }

        writer.Write("- ");
        writer.Write(label);
        writer.Write(": ");
        writer.WriteLine(value.Value.ToString("N0"));
    }

    private sealed record TokenUsage(long? Total, long? Input, long? Output, long? Reasoning, long? Cached);

    private readonly record struct LogEntry
    (
        string Name,
        DateTimeOffset Time,
        string Text,
        string? Category = null,
        Exception? Error = null,
        string? Author = null,
        TokenUsage? Usage = null,
        TaskCompletionSource<string?>? Flush = null
    );
}