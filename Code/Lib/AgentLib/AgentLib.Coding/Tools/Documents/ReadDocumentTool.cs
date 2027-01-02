using System.ComponentModel;
using System.Text;
using System.Text.Json;
using AgentLib.Model;
using AgentLib.Tools;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.Extensions.AI;
using UglyToad.PdfPig.Exceptions;

namespace AgentLib.Coding.Tools.Documents;

internal sealed class ReadDocumentTool
{
    private const string GuideShownKey = "ReadDocument.GuideShown";
    private readonly string? _workspacePath;
    private SessionAdditionalInfo? _pendingGuide;

    private ReadDocumentTool(string? workspacePath, SessionAdditionalInfo additionalInfo)
    {
        _workspacePath = workspacePath;
        if (!additionalInfo.TryGetValue(GuideShownKey, out _))
        {
            _pendingGuide = additionalInfo;
        }
    }

    internal static ToolRegistration CreateRegistration(CodingRunContext context)
    {
        var tool = new ReadDocumentTool(context.WorkspacePath, context.Session.AdditionalInfo);
        return new ToolRegistration
        (
            AIFunctionFactory.Create
            (
                tool.ReadDocument, new AIFunctionFactoryOptions
                {
                    Name = nameof(ReadDocument),
                    Description =
                        "读取 Word（.docx）或 PDF（.pdf）。Word 按逻辑行，PDF 按页及页内行读取。页码和行号从 1 开始，包含结束位置，默认从文档开头读取。辅助命令见 ExecuteCommand 的 help document。",
                    MarshalResult = static (result, _, _) => ValueTask.FromResult(result),
                }
            ), CreatePresentation
        );
    }

    private static ToolCallPresentation CreatePresentation(IDictionary<string, object?> arguments)
    {
        var path = ToolCallPresentationFactory.ForPath(arguments, "filePath");
        int? startPage = ToolCallPresentationFactory.GetInt32(arguments, "startPage");
        int? endPage = ToolCallPresentationFactory.GetInt32(arguments, "endPage");
        int? startLine = ToolCallPresentationFactory.GetInt32(arguments, "startLine");
        int? endLine = ToolCallPresentationFactory.GetInt32(arguments, "endLine");
        if (startLine is null && endLine is null)
        {
            return path with { SecondaryText = FormatRange(startPage, endPage, "页") };
        }

        if (!string.Equals(Path.GetExtension(path.FullTargetText), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return path with { SecondaryText = FormatRange(startLine, endLine, "行") };
        }

        int? lastPage = GetEndPage(startPage, endPage, startLine, endLine);
        return path with { SecondaryText = FormatPdfRange(startPage ?? 1, lastPage, startLine, endLine) };
    }

    internal static int? GetEndPage(int? startPage, int? endPage, int? startLine, int? endLine)
    {
        if (endPage.HasValue)
        {
            return endPage;
        }

        if (endLine.HasValue)
        {
            return startPage ?? 1;
        }

        if (startPage is null && startLine.HasValue)
        {
            return 1;
        }

        return null;
    }

    private static string FormatPdfRange(int firstPage, int? lastPage, int? startLine, int? endLine)
    {
        if (lastPage == firstPage)
        {
            return $"第 {firstPage} 页 · {FormatRange(startLine, endLine, "行")}";
        }

        string from = $"第 {firstPage} 页第 {startLine ?? 1} 行";
        if (lastPage is null)
        {
            return $"从{from}开始";
        }

        string to = endLine.HasValue ? $"第 {endLine} 行" : "末尾";
        return $"{from}至第 {lastPage} 页{to}";
    }

    private static string? FormatRange(int? start, int? end, string unit)
    {
        if (end is null)
        {
            return start.HasValue ? $"从第 {start} {unit}开始" : null;
        }

        int first = start ?? 1;
        return first == end ? $"第 {end} {unit}" : $"第 {first}–{end} {unit}";
    }

    private string ReadDocument
    (
        [Description("文档绝对路径或工作区相对路径。")] string filePath,
        [Description("PDF 起始页。")] int? startPage = null,
        [Description("PDF 结束页。")] int? endPage = null,
        [Description("Word 起始行或 PDF 起始页内的起始行。仅传行范围时读取第一页。")]
        int? startLine = null,
        [Description("Word 结束行或 PDF 结束页内的结束行。省略结束页时针对起始页。")]
        int? endLine = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = filePath;
        int? currentPage = null;
        string Error(string reason) => Format(path, $"读取失败: {reason}");
        try
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return Error("请指定文档路径 filePath。");
            }

            if (Path.IsPathFullyQualified(filePath))
            {
                path = Path.GetFullPath(filePath);
            }
            else
            {
                if (_workspacePath is null)
                {
                    return Error("未设置工作区，请使用绝对路径。");
                }

                path = Path.GetFullPath(filePath, _workspacePath);
                string relative = Path.GetRelativePath(_workspacePath, path);
                if (relative == ".." || relative.StartsWith
                        (".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
                {
                    return Error("相对路径超出了工作区范围。");
                }
            }

            if (startLine < 1 || endLine < 1)
            {
                return Error("startLine 和 endLine 必须从 1 开始。");
            }

            int firstLine = startLine ?? 1;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".doc":
                    return Error("不支持旧版 Word 二进制文档（.doc），请转换为 .docx 后读取。");
                case ".docx":
                    if (startPage.HasValue || endPage.HasValue)
                    {
                        return Error("Word 不支持可靠的物理页码读取，请使用 startLine、endLine 指定逻辑行。");
                    }

                    if (endLine < firstLine)
                    {
                        return Error("endLine 不能早于 startLine。");
                    }

                    return ReadWord(path, firstLine, endLine, cancellationToken);
                case ".pdf":
                    int firstPage = startPage ?? 1;
                    int? lastPage = GetEndPage(startPage, endPage, startLine, endLine);
                    if (firstPage < 1 || lastPage < firstPage)
                    {
                        return Error("PDF 页码从 1 开始，endPage 不能早于 startPage。");
                    }

                    if (firstPage == lastPage && endLine < firstLine)
                    {
                        return Error("同页内 endLine 不能早于 startLine。");
                    }

                    return ReadPdf(path, firstPage, lastPage, firstLine, endLine, ref currentPage, cancellationToken);
                default:
                    return Error("仅支持 Word（.docx）和 PDF（.pdf）文档。");
            }
        }
        catch (PdfDocumentEncryptedException exception)
        {
            return Error($"无法解密加密 PDF，请提供已解密文档。{exception.Message}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            string location = currentPage.HasValue ? $"第 {currentPage} 页" : "";
            string reason = exception switch
            {
                FileNotFoundException or DirectoryNotFoundException => "文件或目录不存在",
                UnauthorizedAccessException => "没有文件访问权限",
                IOException when exception is not FileFormatException => "文件访问失败",
                _ when string.Equals(Path.GetExtension(path), ".docx", StringComparison.OrdinalIgnoreCase) =>
                    "解析 Word 失败，请检查格式、文件损坏或密码保护（不支持加密文档）",
                _ => "打开或解析文档失败"
            };
            return Error($"{location}{reason}：{exception.Message} {exception.InnerException?.Message}".TrimEnd());
        }
    }

    private string ReadWord(string path, int firstLine, int? endLine, CancellationToken cancellationToken)
    {
        var body = new StringBuilder();
        using var document = WordprocessingDocument.Open(path, false);
        var lines = WordDocumentReader.ReadLines(document, cancellationToken);
        var result = AppendLines(body, lines, null, firstLine, endLine, cancellationToken);
        var info = new StringBuilder("文档类型: Word").AppendLine();
        if (result.LastLine == 0)
        {
            info.Append(result.HasLines ? "读取状态: 指定范围没有内容" : "读取状态: 未提取到可读文本");
            return Format(path, info.ToString());
        }

        info.AppendLine($"逻辑行范围: {firstLine}-{result.LastLine}");
        if (result.NextLine is int next)
        {
            AppendContinuation(info, null, next, null, endLine);
        }
        else if (!result.HasText)
        {
            info.Append("读取状态: 指定范围未提取到可读文本");
        }
        else
        {
            info.Append(result.LastLine == endLine ? "读取状态: 已完成指定范围" : "读取状态: 已读完");
        }

        return Format(path, info.ToString(), body);
    }

    private string ReadPdf
    (
        string path, int firstPage, int? endPage, int firstLine,
        int? endLine, ref int? currentPage, CancellationToken cancellationToken
    )
    {
        using var pdf = new PdfDocumentReader(path, cancellationToken);
        if (pdf.NumberOfPages == 0)
        {
            return Format(path, "文档类型: PDF\n总页数: 0\n读取状态: 没有可读取的页面");
        }

        if (firstPage > pdf.NumberOfPages || endPage > pdf.NumberOfPages)
        {
            return Format(path, $"读取失败: PDF 页码超出范围，总页数: {pdf.NumberOfPages}。");
        }

        int lastPage = endPage ?? pdf.NumberOfPages;
        var body = new StringBuilder();
        var info = new StringBuilder("文档类型: PDF").AppendLine().AppendLine($"总页数: {pdf.NumberOfPages}");
        bool hasText = false;
        for (int page = firstPage;; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            currentPage = page;
            int from = page == firstPage ? firstLine : 1;
            int? to = page == lastPage ? endLine : null;
            var lines = pdf.ReadLines(page, cancellationToken);
            var result = AppendLines(body, lines, page, from, to, cancellationToken);
            hasText |= result.HasText;
            if (result.NextLine is null && page < lastPage)
            {
                continue;
            }

            bool pageDeferred = result.NextLine.HasValue && result.LastLine == 0;
            int through = pageDeferred ? page - 1 : page;
            info.AppendLine($"读取范围: {FormatRange(firstPage, through, "页")}");
            if (result.LastLine > 0)
            {
                info.AppendLine($"当前页: {page}").AppendLine($"页内行范围: {from}-{result.LastLine}");
            }

            if (result.NextLine is int next)
            {
                AppendContinuation(info, page, next, endPage, endLine);
            }
            else if (!hasText)
            {
                info.Append("读取状态: 指定范围没有可读文本");
            }
            else if (page < pdf.NumberOfPages || result.LastLine == endLine)
            {
                info.Append("读取状态: 已完成指定范围");
            }
            else
            {
                info.Append("读取状态: 已读完");
            }

            return Format(path, info.ToString(), body);
        }
    }

    private static void AppendContinuation(StringBuilder info, int? page, int line, int? endPage, int? endLine)
    {
        bool withinPage = page.HasValue && line > 1;
        info.AppendLine(withinPage ? "读取状态: 当前页尚未读完" : "读取状态: 尚未读完");
        if (page is null)
        {
            info.Append($"下一次读取: startLine={line}");
        }
        else
        {
            info.Append($"下一次读取: startPage={page}");
            if (withinPage)
            {
                info.Append($", startLine={line}");
            }
        }

        if (endPage.HasValue)
        {
            info.Append($", endPage={endPage}");
        }

        if (endLine.HasValue)
        {
            info.Append($", endLine={endLine}");
        }
    }

    private static (int LastLine, int? NextLine, bool HasLines, bool HasText) AppendLines
    (
        StringBuilder body,
        IEnumerable<DocumentLine> lines, int? page, int startLine, int? endLine, CancellationToken cancellationToken
    )
    {
        string heading = page.HasValue ? $"## 第 {page} 页\n\n" : "";
        // 枚举 PDF 行会触发整页布局，正文已满时留到续读。
        if (page.HasValue && body.Length + heading.Length >= DocumentLine.MaxCharacters)
        {
            return (0, startLine, false, false);
        }

        int last = 0;
        bool hasLines = false;
        bool hasText = false;
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasLines = true;
            if (line.LineNumber < startLine)
            {
                continue;
            }

            // 页标题和第一行一起提交，续读时不会留下孤立的标题。
            string prefix = $"{line.LineNumber}: ";
            if (body.Length > 0 && body.Length + heading.Length + prefix.Length + line.Text.Length + 1 >
                DocumentLine.MaxCharacters)
            {
                return (last, line.LineNumber, true, hasText);
            }

            hasText |= !string.IsNullOrWhiteSpace(line.Text);
            body.Append(heading).Append(prefix).Append(line.Text).Append('\n');
            heading = "";
            last = line.LineNumber;
            if (last == endLine)
            {
                break;
            }
        }

        if (page.HasValue && last == 0)
        {
            string message = hasLines
                ? "指定行范围没有内容。\n"
                : "当前页面未提取到文本，可能是空白页、扫描件或图片型页面。可用 ExecuteCommand 的 document images 尝试提取内嵌图片。\n";
            if (body.Length + heading.Length + message.Length > DocumentLine.MaxCharacters)
            {
                return (0, startLine, hasLines, false);
            }

            body.Append(heading).Append(message);
        }

        return (last, null, hasLines, hasText);
    }

    private string Format(string path, string metadata, StringBuilder? body = null)
    {
        var output = new StringBuilder().AppendLine("<MetaData>").AppendLine($"文件: {path}")
            .AppendLine(metadata).AppendLine("</MetaData>").AppendLine();
        if (Interlocked.Exchange(ref _pendingGuide, null) is { } additionalInfo)
        {
            additionalInfo.Set(GuideShownKey, new JsonSessionAdditionalInfo(JsonSerializer.SerializeToElement(true)));
            output.AppendLine
            (
                """
                <ToolGuide>
                大型文档可通过 ExecuteCommand 的 help document 查看目录、搜索、Markdown 导出及图片提取命令。
                复杂或个性化读取推荐编写 .NET 10 单文件应用，使用 DocumentFormat.OpenXml 或 PdfPig，通过 dotnet run 执行。若未启用，请告知用户在聊天设置中开启 dotnet run。
                也可编写专用单元测试项目，用多个测试用例作为不同的文档读取入口，通过 run_tests 筛选执行。此时用例承担文档读取而非单元测试职责，仅复用测试框架的多入口能力。
                </ToolGuide>
                """
            ).AppendLine();
        }

        return output.Append(body).ToString();
    }
}