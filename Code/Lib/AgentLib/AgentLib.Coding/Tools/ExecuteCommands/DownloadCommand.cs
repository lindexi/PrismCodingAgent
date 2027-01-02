namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class DownloadCommand : ICommandHandler
{
    private readonly string? _workspacePath;
    private readonly HttpClient? _client;

    internal DownloadCommand(string? workspacePath, HttpClient? client = null)
    {
        _workspacePath = workspacePath;
        _client = client;
    }

    public string Topic => "download";
    public string Summary => "下载文件到工作区";
    public string Usage => """
        download <url> [-o <filePath>] [--overwrite] [--timeout <seconds>]
        默认保存到当前工作目录，未指定工作目录时使用工作区根目录。同名文件已存在时默认报错。
        -o, --output 指定输出文件，支持绝对路径，相对路径基于工作目录。
        --overwrite 允许覆盖同名文件。
        --timeout 下载总超时时间，单位为秒，须为正整数。默认 600 秒（10 分钟）。
        示例：["download", "https://example.com/report.pdf", "-o", "Docs/report.pdf"]
        """;

    public bool CanHandle(ReadOnlySpan<string> argv) => argv is ["download", ..];

    public async Task<string> RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(_workspacePath))
            return CommandResult.Format("不可用", Topic, detail: "请先选择工作区。");

        if (argv.Length < 2 || !Uri.TryCreate(argv.Span[1], UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return CommandResult.Format("参数错误", Topic, detail: Usage);

        string? output = null;
        bool overwrite = false;
        TimeSpan? timeout = null;
        for (int i = 2; i < argv.Length; i++)
        {
            switch (argv.Span[i])
            {
                case "--overwrite" when !overwrite:
                    overwrite = true;
                    break;
                case "--timeout" when timeout is null && i + 1 < argv.Length:
                    if (!int.TryParse(argv.Span[++i], out int seconds) || seconds <= 0 || seconds > (uint.MaxValue - 1) / 1000)
                        return CommandResult.Format("参数错误", Topic, detail: "--timeout 须为 1 至 4294967 之间的整数，单位为秒。");
                    timeout = TimeSpan.FromSeconds(seconds);
                    break;
                case "-o" or "--output" when output is null && i + 1 < argv.Length:
                    output = argv.Span[++i];
                    if (string.IsNullOrWhiteSpace(output) || output is "--overwrite" or "--timeout" or "-o" or "--output" || Path.EndsInDirectorySeparator(output))
                        return CommandResult.Format("参数错误", Topic, detail: Usage);
                    break;
                default:
                    return CommandResult.Format("参数错误", Topic, detail: Usage);
            }
        }

        try
        {
            string root = Path.GetFullPath(_workspacePath);
            string directory = Path.GetFullPath(workingDirectory ?? root, root);
            string? path = output is null ? null : Path.GetFullPath(output, directory);
            if (path is not null && !overwrite && File.Exists(path))
                return FileExists(root, path);

            using var ownedClient = _client is null ? new HttpClient { Timeout = Timeout.InfiniteTimeSpan } : null;
            var client = ownedClient ?? _client!;
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout ?? TimeSpan.FromMinutes(10));
            var downloadToken = timeoutSource.Token;
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, downloadToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return CommandResult.Format("失败", Topic, detail: $"HTTP {(int)response.StatusCode} {response.StatusCode}");

            if (path is null)
            {
                path = Path.Combine(directory, GetFileName(response, uri));
                if (!overwrite && File.Exists(path))
                    return FileExists(root, path);
            }

            downloadToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? throw new ArgumentException("输出路径必须指定文件名。"));
            await using var file = new FileStream(path, new FileStreamOptions
            {
                Mode = overwrite ? FileMode.Create : FileMode.CreateNew,
                Access = FileAccess.Write,
                Options = FileOptions.Asynchronous,
            });
            await response.Content.CopyToAsync(file, downloadToken).ConfigureAwait(false);
            return CommandResult.Format("成功", Topic, detail: $"文件: {Path.GetRelativePath(root, path)}\n文件大小: {file.Position} 字节\n内容类型: {response.Content.Headers.ContentType?.MediaType ?? "未知"}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CommandResult.Format("失败", Topic, detail: $"下载 {uri.Host} 超时。");
        }
        catch (Exception ex) when (ex is HttpRequestException or ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return CommandResult.Format("失败", Topic, detail: $"下载 {uri.Host} 失败：{ex.GetBaseException().Message}");
        }
    }

    private string FileExists(string root, string path) =>
        CommandResult.Format("失败", Topic, detail: $"目标文件已存在：{Path.GetRelativePath(root, path)}，请更换路径或指定 --overwrite。");

    private static string GetFileName(HttpResponseMessage response, Uri requestUri)
    {
        var headers = response.Content.Headers;
        var disposition = headers.ContentDisposition;
        var uri = response.RequestMessage?.RequestUri ?? requestUri;
        return FileNameOnly(disposition?.FileNameStar) ?? FileNameOnly(disposition?.FileName)
            ?? FileNameOnly(Uri.UnescapeDataString(uri.AbsolutePath)) ?? headers.ContentType?.MediaType switch
            {
                "application/pdf" => "download.pdf",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "download.docx",
                "image/png" => "download.png",
                "image/jpeg" => "download.jpg",
                _ => "download.bin",
            };
    }

    private static string? FileNameOnly(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string name = Path.GetFileName(value.Trim('"').Replace('\\', '/')).Trim();
        return name.Length == 0 || name.EndsWith('.') || name.Any(char.IsControl) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            ? null : name;
    }
}
