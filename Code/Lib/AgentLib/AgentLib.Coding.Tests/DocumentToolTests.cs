using AgentLib.Coding.Tools.Documents;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.AI;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class DocumentToolTests
{
    private readonly string _workspace = Directory.CreateTempSubdirectory().FullName;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    public async Task ReadWordReturnsNumberedLinesWithoutCreatingOtherFiles()
    {
        CreateWord();

        string result = await ReadAsync(new() { ["filePath"] = "notes.docx" });

        StringAssert.Contains(result, "读取状态: 已读完");
        StringAssert.Contains(result.ReplaceLineEndings("\n"), "1: # 会议记录\n2: 更新 API\n3: 发布说明");
        Assert.HasCount(1, Directory.GetFileSystemEntries(_workspace));
    }

    [TestMethod]
    public async Task ReadWordSelectsLogicalLinesInsideParagraph()
    {
        CreateWord();

        string result = await ReadAsync(new() { ["filePath"] = "notes.docx", ["startLine"] = 2, ["endLine"] = 2 });

        StringAssert.Contains(result, "已完成指定范围");
        StringAssert.Contains(result, "2: 更新 API");
        Assert.DoesNotContain("会议记录", result);
        Assert.DoesNotContain("发布说明", result);
    }

    [TestMethod]
    public async Task ReadWordKeepsTableRowsBetweenParagraphs()
    {
        static TableCell Cell(string text) => new(new Paragraph(new Run(new Text(text))));

        using (var word = WordprocessingDocument.Create(Path.Combine(_workspace, "tasks.docx"),
            DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            word.AddMainDocumentPart().Document = new Document(new Body(
                new Paragraph(new Run(new Text("任务清单"))),
                new Table(new TableGrid(new GridColumn(), new GridColumn()),
                    new TableRow(Cell("任务"), Cell("状态")),
                    new TableRow(Cell("发布"), Cell("完成"))),
                new Paragraph(new Run(new Text("合计一项")))));
        }

        string result = await ReadAsync(new() { ["filePath"] = "tasks.docx" });

        StringAssert.Contains(result.ReplaceLineEndings("\n"),
            "1: 任务清单\n2: | 任务 | 状态 |\n3: | --- | --- |\n4: | 发布 | 完成 |\n5: 合计一项");
    }

    [TestMethod]
    public async Task ReadPdfSelectsLineOnOriginalPage()
    {
        CreatePdf();

        string result = await ReadAsync(new()
        {
            ["filePath"] = Path.Combine(_workspace, "report.pdf"),
            ["startPage"] = 2, ["endPage"] = 2, ["startLine"] = 2, ["endLine"] = 2,
        });

        StringAssert.Contains(result, "总页数: 2");
        StringAssert.Contains(result, "## 第 2 页");
        StringAssert.Contains(result, "2: Release");
        Assert.DoesNotContain("Overview", result);
        Assert.DoesNotContain("Schedule", result);
    }

    [TestMethod]
    public async Task OutlineLocatesWordHeading()
    {
        CreateWord();

        string result = await CommandAsync("document", "outline", "notes.docx");

        StringAssert.Contains(result, "[行 1] 会议记录");
        Assert.DoesNotContain("发布说明", result);
    }

    [TestMethod]
    public async Task SearchWordIgnoresCaseAndReportsLogicalLine()
    {
        CreateWord();

        string result = await CommandAsync("document", "search", "notes.docx", "api");

        StringAssert.Contains(result, "第 2 行: 更新 API");
    }

    [TestMethod]
    public async Task SearchPdfReportsPageAndLocalLine()
    {
        CreatePdf();

        string result = await CommandAsync("document", "search", "report.pdf", "release", "--start-page", "2");

        StringAssert.Contains(result, "第 2 页，第 2 行: Release");
    }

    [TestMethod]
    public async Task ExportWordWritesOnlyMarkdownToRequestedPath()
    {
        CreateWord();

        string result = await CommandAsync("document", "export", "notes.docx", "-o", "out/notes.md");

        StringAssert.Contains(result, "状态: 成功");
        CollectionAssert.AreEqual(new[] { "# 会议记录", "更新 API", "发布说明" },
            await File.ReadAllLinesAsync(Path.Combine(_workspace, "out", "notes.md"), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ExportPdfKeepsOriginalPageNumberForSelectedPage()
    {
        CreatePdf();

        string result = await CommandAsync("document", "export", "report.pdf", "-o", "report.md",
            "--start-page", "2", "--end-page", "2");

        StringAssert.Contains(result, "状态: 成功");
        CollectionAssert.AreEqual(new[] { "## 第 2 页", "Schedule", "Release" },
            await File.ReadAllLinesAsync(Path.Combine(_workspace, "report.md"), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ExportPreservesExistingFileByDefault()
    {
        string path = await CreateWordWithExistingOutputAsync();

        string result = await CommandAsync("document", "export", "notes.docx", "-o", "notes.md");

        StringAssert.Contains(result, "--overwrite");
        Assert.AreEqual("original", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ExportReplacesExistingFileWithOverwrite()
    {
        string path = await CreateWordWithExistingOutputAsync();

        string result = await CommandAsync("document", "export", "notes.docx", "-o", "notes.md", "--overwrite");

        StringAssert.Contains(result, "状态: 成功");
        StringAssert.StartsWith(await File.ReadAllTextAsync(path, TestContext.CancellationToken), "# 会议记录");
    }

    [TestMethod]
    public async Task ExportRejectsSourcePathEvenWithOverwrite()
    {
        CreateWord();

        string result = await CommandAsync("document", "export", "notes.docx", "-o", "./notes.docx", "--overwrite");

        StringAssert.Contains(result, "不能覆盖源文档");
        StringAssert.Contains(await ReadAsync(new() { ["filePath"] = "notes.docx" }), "会议记录");
    }

    [TestMethod]
    public async Task ImagesReportsZeroForTextOnlyWord()
    {
        CreateWord();

        string result = await CommandAsync("document", "images", "notes.docx", "-o", "pictures");

        StringAssert.Contains(result, "提取图片: 0 张");
    }

    private async Task<string> ReadAsync(AIFunctionArguments arguments)
    {
        var tool = (AIFunction)ReadDocumentTool.CreateRegistration(ToolRegistrationTestContext.Create(_workspace)).Tool;
        return Assert.IsInstanceOfType<string>(await tool.InvokeAsync(arguments, TestContext.CancellationToken));
    }

    private async Task<string> CommandAsync(params string[] argv)
    {
        var tool = (AIFunction)ExecuteCommandTool.CreateRegistration(ToolRegistrationTestContext.Create(_workspace)).Tool;
        var arguments = new AIFunctionArguments { ["argv"] = argv };
        return Assert.IsInstanceOfType<string>(await tool.InvokeAsync(arguments, TestContext.CancellationToken));
    }

    private async Task<string> CreateWordWithExistingOutputAsync()
    {
        CreateWord();
        string path = Path.Combine(_workspace, "notes.md");
        await File.WriteAllTextAsync(path, "original", TestContext.CancellationToken);
        return path;
    }

    private void CreateWord()
    {
        using var word = WordprocessingDocument.Create(Path.Combine(_workspace, "notes.docx"),
            DocumentFormat.OpenXml.WordprocessingDocumentType.Document);
        word.AddMainDocumentPart().Document = new Document(new Body(
            new Paragraph(new ParagraphProperties(new OutlineLevel { Val = 0 }), new Run(new Text("会议记录"))),
            new Paragraph(new Run(new Text("更新 API"), new Break(), new Text("发布说明")))));
    }

    private void CreatePdf()
    {
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(300, 300).AddText("Overview", 12, new PdfPoint(30, 250), font);
        var page = builder.AddPage(300, 300);
        page.AddText("Schedule", 12, new PdfPoint(30, 250), font);
        page.AddText("Release", 12, new PdfPoint(30, 220), font);
        File.WriteAllBytes(Path.Combine(_workspace, "report.pdf"), builder.Build());
    }
}
