using System.Text;
using AgentLib.Coding.Tools.Documents;
using DocumentFormat.OpenXml.Packaging;
using UglyToad.PdfPig.Exceptions;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class DocumentCommand : ICommandHandler
{
    public string Topic => "document";
    public string Summary => "DOCX 和 PDF 文档处理";

    public string Usage => """
                           document outline <file.docx> [--start-line <line>] [--end-line <line>]
                           document outline <file.pdf> [--start-page <page>] [--end-page <page>]
                           document search <filePath> <keyword> [--start-page <page>] [--end-page <page>] [--start-line <line>] [--end-line <line>]
                           document export <filePath> -o <outputPath> [--overwrite] [--start-page <page>] [--end-page <page>] [--start-line <line>] [--end-line <line>]
                           document images <filePath> -o <directory> [--overwrite] [--start-page <page>] [--end-page <page>]
                           路径相对于工作目录，也可用绝对路径。范围从 1 开始，包含结束位置，默认全文。
                           Word (.docx) 按逻辑行，不支持页码。PDF 按实际页，行号分别针对起始页和结束页；仅指定行时针对第一页，指定结束行但未指定结束页时针对起始页。
                           outline 列出 Word 标题或 PDF 书签。search 逐行搜索普通文本，忽略大小写，按返回位置续搜。
                           export 流式写入 UTF-8 Markdown。images 提取内嵌图片，不渲染页面。输出同名文件默认报错，仅 --overwrite 允许覆盖。
                           示例：["document", "search", "技术规范.pdf", "重连", "--start-page", "235", "--start-line", "12"]
                           """;

    /// <summary>匹配文档命令组。</summary>
    public bool CanHandle(ReadOnlySpan<string> argv) => argv is ["document", ..];

    /// <summary>按工作目录解析输入和输出路径，执行指定的文档操作。</summary>
    public async Task<string> RunAsync
        (ReadOnlyMemory<string> argv, string? workingDirectory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (argv.Length < 3 || argv.Span[1] is not ("outline" or "search" or "export" or "images") ||
            string.IsNullOrWhiteSpace(argv.Span[2]))
        {
            return CommandResult.Format("参数错误", Topic, detail: Usage);
        }

        string action = argv.Span[1];
        string command = $"document {action}";
        string path = argv.Span[2];
        string? output = null;
        bool overwrite = false;
        bool writes = action is "export" or "images";
        int? startPage = null, endPage = null, startLine = null, endLine = null;
        string Invalid(string reason) => CommandResult.Format("参数错误", command, detail: $"文件: {path}\n{reason}");
        if (action == "search" && (argv.Length < 4 || string.IsNullOrEmpty(argv.Span[3])))
        {
            return Invalid("请指定搜索关键词。\n" + Usage);
        }

        var options = action == "search" ? argv[4..] : argv[3..];
        while (!options.IsEmpty)
        {
            string option = options.Span[0];
            if (option == "--overwrite" && writes && !overwrite)
            {
                overwrite = true;
                options = options[1..];
                continue;
            }

            if (options.Length < 2 || string.IsNullOrWhiteSpace(options.Span[1]))
            {
                return Invalid($"参数无效或缺少值：{option}\n{Usage}");
            }

            string value = options.Span[1];
            options = options[2..];
            if (option == "-o" && writes && output == null)
            {
                if (value is "--overwrite" or "--start-page" or "--end-page" or "--start-line" or "--end-line" or "-o")
                {
                    return Invalid("请在 -o 后指定输出路径。");
                }

                output = value;
                continue;
            }

            if (!int.TryParse(value, out int number) || number < 1)
            {
                return Invalid($"无效参数 {option} {value}，页码和行号须为正整数。\n{Usage}");
            }

            switch (option)
            {
                case "--start-page" when startPage == null: startPage = number; break;
                case "--end-page" when endPage == null: endPage = number; break;
                case "--start-line" when startLine == null && action != "images": startLine = number; break;
                case "--end-line" when endLine == null && action != "images": endLine = number; break;
                default: return Invalid($"不支持或重复的参数：{option}\n{Usage}");
            }
        }

        if (writes && output == null)
        {
            return Invalid("请使用 -o 指定输出路径。\n" + Usage);
        }

        try
        {
            path = ResolvePath(path, workingDirectory);
            if (output != null)
            {
                output = ResolvePath(output, workingDirectory);
            }

            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".doc")
            {
                return Invalid("不支持旧版 Word 二进制文档（.doc），请转换为 .docx 后读取。");
            }

            if (extension is not (".docx" or ".pdf"))
            {
                return Invalid("仅支持 Word（.docx）和 PDF（.pdf）文档。");
            }

            bool isPdf = extension == ".pdf";
            if (!isPdf && (startPage != null || endPage != null))
            {
                return Invalid("Word 不支持可靠的物理页码，请使用逻辑行。");
            }

            int firstPage = startPage ?? 1;
            if (isPdf && action == "outline" && (startLine != null || endLine != null))
            {
                return Invalid("PDF 书签请使用 --start-page 和 --end-page 指定页码范围。");
            }

            if (isPdf)
            {
                endPage = ReadDocumentTool.GetEndPage(startPage, endPage, startLine, endLine);
            }

            if (endPage < firstPage || (!isPdf || endPage == firstPage) && endLine < startLine)
            {
                return Invalid("结束位置不能早于起始位置。");
            }

            // 即使选定范围为空，也要在输出关闭前保持源文档打开，防止通过别名覆盖源文件。
            using var word = isPdf ? null : WordprocessingDocument.Open(path, false);
            using var pdf = isPdf ? new PdfDocumentReader(path, cancellationToken) : null;
            if (pdf != null && (firstPage > pdf.NumberOfPages || endPage > pdf.NumberOfPages))
            {
                return Invalid($"PDF 页码超出范围，总页数: {pdf.NumberOfPages}。");
            }

            int lastPage = endPage ?? pdf?.NumberOfPages ?? 1;
            string info = $"文件: {path}" + (pdf == null ? "" : $"\n总页数: {pdf.NumberOfPages}");

            if (action == "images")
            {
                var pages = Enumerable.Range(firstPage, lastPage - firstPage + 1);
                return await ImagesAsync
                    (info, path, output!, overwrite, word, pdf, pages, cancellationToken).ConfigureAwait(false);
            }

            if (action == "outline" && pdf != null)
            {
                return Outline(info, PdfHeadings(pdf, startPage, endPage, cancellationToken), true, null);
            }

            var lines = pdf == null
                ? SelectLines(WordDocumentReader.ReadLines(word!, cancellationToken), startLine, endLine)
                : ReadPdfLines(pdf, firstPage, lastPage, startLine, endLine, action == "export", cancellationToken);
            if (action == "outline")
            {
                return Outline(info, WordHeadings(lines), false, endLine);
            }

            if (action == "search")
            {
                return Search(info, argv.Span[3], lines, endPage, endLine);
            }

            string from = $"第 {startLine ?? 1} 行";
            string to = endLine == null ? "末尾" : $"第 {endLine} 行";
            string range = isPdf ? $"第 {firstPage} 页{from}至第 {lastPage} 页{to}" : $"{from}至{to}";
            return await ExportAsync(info, path, output!, overwrite, range, lines, cancellationToken).ConfigureAwait
                (false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            string target = output == null ? "" : $"\n输出: {output}";
            string reason = ex.GetBaseException() switch
            {
                PdfDocumentEncryptedException => "无法解密加密 PDF，请提供已解密文档。",
                FileFormatException or InvalidDataException or OpenXmlPackageException => "请检查文档格式、损坏或密码保护（不支持加密文档）。",
                _ => ""
            };
            var detail = new StringBuilder($"文件: {path}{target}\n{reason}{ex.Message}");
            for (var cause = ex.InnerException; cause != null; cause = cause.InnerException)
            {
                detail.AppendLine().Append(cause.Message);
            }

            return CommandResult.Format("失败", command, detail: detail.ToString());
        }
    }

    private static string ResolvePath(string path, string? workingDirectory)
    {
        if (Path.IsPathFullyQualified(path))
        {
            return Path.GetFullPath(path);
        }

        if (string.IsNullOrWhiteSpace(workingDirectory))
        {
            throw new ArgumentException("未指定工作目录，请使用绝对路径。");
        }

        return Path.GetFullPath(path, workingDirectory);
    }

    private static IEnumerable<DocumentLine> ReadPdfLines
    (
        PdfDocumentReader pdf, int firstPage, int lastPage,
        int? startLine, int? endLine, bool includeTitles, CancellationToken cancellationToken
    )
    {
        foreach (int page in Enumerable.Range(firstPage, lastPage - firstPage + 1))
        {
            var lines = SelectLines
            (
                pdf.ReadLines(page, cancellationToken),
                page == firstPage ? startLine : null, page == lastPage ? endLine : null
            );
            // 首次枚举成功后才返回页标题，避免首个页面解析失败时覆盖旧文件。
            using var iterator = lines.GetEnumerator();
            bool hasLine = iterator.MoveNext();
            if (includeTitles)
            {
                yield return new DocumentLine(page, 0, $"## 第 {page} 页");
            }

            while (hasLine)
            {
                yield return iterator.Current;
                hasLine = iterator.MoveNext();
            }
        }
    }

    private static IEnumerable<DocumentLine> SelectLines(IEnumerable<DocumentLine> lines, int? start, int? end)
    {
        foreach (var line in lines)
        {
            if (line.LineNumber < start)
            {
                continue;
            }

            yield return line;
            if (line.LineNumber == end)
            {
                yield break;
            }
        }
    }

    private static IEnumerable<(int? Line, string Text)> WordHeadings(IEnumerable<DocumentLine> lines)
    {
        foreach (var line in lines)
        {
            if (line.HeadingLevel is not int level)
            {
                continue;
            }

            string indent = new(' ', (level - 1) * 4);
            string title = line.Text[(Math.Min(level, 6) + 1)..];
            yield return (line.LineNumber, $"{indent}[行 {line.LineNumber}] {title}");
        }
    }

    private static IEnumerable<(int? Line, string Text)> PdfHeadings
        (PdfDocumentReader pdf, int? start, int? end, CancellationToken cancellationToken)
    {
        foreach (var bookmark in pdf.ReadBookmarks(cancellationToken))
        {
            if (bookmark.PageNumber < start || bookmark.PageNumber > end ||
                bookmark.PageNumber == null && (start != null || end != null))
            {
                continue;
            }

            string target = bookmark.PageNumber is int page ? $"第 {page} 页" : "无当前文档页码";
            yield return (null, $"{new string(' ', Math.Max(0, bookmark.Level - 1) * 4)}[{target}] {bookmark.Title}");
        }
    }

    private static string Outline(string info, IEnumerable<(int? Line, string Text)> entries, bool isPdf, int? endLine)
    {
        var body = new StringBuilder();
        foreach (var (line, entry) in entries)
        {
            if (AppendEntry(body, entry))
            {
                continue;
            }

            if (body.Length == 0)
            {
                int length = Math.Min(entry.Length, DocumentLine.MaxCharacters);
                if (char.IsHighSurrogate(entry[length - 1]))
                {
                    length--;
                }

                body.Append(entry, 0, length);
                if (line != null)
                {
                    continue;
                }
            }

            if (line != null)
            {
                string next = $"--start-line {line}" + (endLine == null ? "" : $" --end-line {endLine}");
                info += $"\n目录尚未显示完毕，请使用 {next} 继续查看。";
            }

            return CommandResult.Format
                ("成功", "document outline", detail: info, standardOutput: body.ToString(), truncated: true);
        }

        if (body.Length == 0)
        {
            body.Append($"未发现{(isPdf ? "对应的文档书签" : "文档标题")}，可使用 document search 搜索相关内容。");
        }

        return CommandResult.Format("成功", "document outline", detail: info, standardOutput: body.ToString());
    }

    private static string Search
        (string info, string keyword, IEnumerable<DocumentLine> lines, int? endPage, int? endLine)
    {
        var body = new StringBuilder();
        string detail = $"{info}\n关键词: {keyword}";
        bool hasText = false;
        foreach (var line in lines)
        {
            hasText |= !string.IsNullOrWhiteSpace(line.Text);
            if (!line.Text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string page = line.PageNumber.HasValue ? $"第 {line.PageNumber} 页，" : "";
            string entry = $"{page}第 {line.LineNumber} 行: {line.Text}";
            if (body.Length == 0)
            {
                body.AppendLine(entry);
                continue;
            }

            if (AppendEntry(body, entry))
            {
                continue;
            }

            string next = line.PageNumber.HasValue ? $"--start-page {line.PageNumber} " : "";
            next += $"--start-line {line.LineNumber}";
            if (endPage != null)
            {
                next += $" --end-page {endPage}";
            }

            if (endLine != null)
            {
                next += $" --end-line {endLine}";
            }

            detail += $"\n搜索结果尚未显示完毕，请使用 {next} 继续搜索。";
            break;
        }

        if (body.Length == 0)
        {
            body.Append(hasText ? "未找到匹配内容。" : "指定范围未提取到可读文本。");
        }

        return CommandResult.Format("成功", "document search", detail: detail, standardOutput: body.ToString());
    }

    private static bool AppendEntry(StringBuilder body, string entry)
    {
        if (body.Length + entry.Length + Environment.NewLine.Length > DocumentLine.MaxCharacters)
        {
            return false;
        }

        body.AppendLine(entry);
        return true;
    }

    private static FileStream CreateOutput(string source, string output, bool overwrite)
    {
        if (string.Equals
            (
                source, output,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
            ))
        {
            throw new IOException($"不能覆盖源文档：{source}");
        }

        try
        {
            var file = new FileStream
            (
                output, new FileStreamOptions
                {
                    Access = FileAccess.Write,
                    Mode = overwrite ? FileMode.OpenOrCreate : FileMode.CreateNew,
                    Share = FileShare.None,
                    Options = FileOptions.Asynchronous,
                }
            );
            try
            {
                // 先取得独占访问权，再截断文件，避免通过其他路径破坏仍在读取的文档。
                if (overwrite)
                {
                    file.SetLength(0);
                }

                return file;
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }
        catch (IOException ex) when (!overwrite && File.Exists(output))
        {
            throw new IOException($"目标文件已存在：{output}，请更换路径或指定 --overwrite。", ex);
        }
    }

    private static async Task<string> ExportAsync
    (
        string info, string path, string output, bool overwrite, string range,
        IEnumerable<DocumentLine> lines, CancellationToken cancellationToken
    )
    {
        using var iterator = lines.GetEnumerator();
        bool hasLine = iterator.MoveNext();
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(output) ?? throw new ArgumentException("输出路径必须指定文件名。"));
        await using var file = CreateOutput(path, output, overwrite);
        long count = 0;
        bool hasText = false;
        try
        {
            await using var writer = new StreamWriter(file, leaveOpen: true);
            while (hasLine)
            {
                var line = iterator.Current;
                hasText |= line.LineNumber != 0 && !string.IsNullOrWhiteSpace(line.Text);
                await writer.WriteLineAsync(line.Text.AsMemory(), cancellationToken).ConfigureAwait(false);
                count++;
                hasLine = iterator.MoveNext();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException($"导出{range}时中断，已处理 {count} 行，输出文件可能不完整。", ex);
        }

        string detail = $"{info}\n导出范围: {range}\n输出文件: {output}\n输出行数: {count}";
        if (!hasText)
        {
            detail += "\n指定范围未提取到可读文本。";
        }

        return CommandResult.Format("成功", "document export", detail: detail);
    }

    private static async Task<string> ImagesAsync
    (
        string info, string path, string directory, bool overwrite, WordprocessingDocument? word,
        PdfDocumentReader? pdf,
        IEnumerable<int> pages, CancellationToken cancellationToken
    )
    {
        var body = new StringBuilder();
        int count = 0, failed = 0;
        bool truncated = false;
        string? firstError = null;
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(directory);
        if (pdf == null)
        {
            foreach (var image in WordDocumentReader.ReadImages(word!, cancellationToken))
            {
                string file = Path.Combine(directory, $"image{image.Index}{image.Extension}");
                string position = $"第 {image.LineNumber} 行";
                try
                {
                    await using var stream = CreateOutput(path, file, overwrite);
                    await image.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new IOException($"{position}图片写入失败：{file}", ex);
                }

                count++;
                if (!truncated)
                {
                    truncated = !AppendEntry(body, $"{position}: {file} {image.Description}".TrimEnd());
                }
            }
        }
        else
        {
            foreach (int page in pages)
            {
                foreach (var image in pdf.ReadImages(page, cancellationToken))
                {
                    string position = $"第 {page} 页图片 {image.Index}（{image.Bounds}）";
                    if (image.Error is { } error)
                    {
                        failed++;
                        string message = $"{position}: {error}";
                        if (!truncated)
                        {
                            truncated = !AppendEntry(body, message);
                        }

                        if (truncated)
                        {
                            firstError ??= message;
                        }

                        continue;
                    }

                    string file = Path.Combine(directory, $"page-{page}-image-{image.Index}{image.Extension}");
                    try
                    {
                        await using var stream = CreateOutput(path, file, overwrite);
                        await stream.WriteAsync(image.Data, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        throw new IOException($"{position}写入失败：{file}", ex);
                    }

                    count++;
                    if (!truncated)
                    {
                        truncated = !AppendEntry(body, $"{position}: {file}");
                    }
                }
            }
        }

        string detail = $"{info}\n输出目录: {directory}\n提取图片: {count} 张，提取失败: {failed} 张";
        if (firstError != null)
        {
            detail += $"\n未列出的错误示例: {firstError}";
        }

        return CommandResult.Format
        (
            failed == 0 ? "成功" : count == 0 ? "失败" : "部分成功", "document images",
            detail: detail, standardOutput: body.ToString(), truncated: truncated
        );
    }
}