using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using UglyToad.PdfPig.DocumentLayoutAnalysis.ReadingOrderDetector;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Fonts;
using UglyToad.PdfPig.Outline;
using UglyToad.PdfPig.Tokens;

namespace AgentLib.Coding.Tools.Documents;

internal sealed class PdfDocumentReader : IDisposable
{
    private readonly FileStream _stream;
    private readonly PdfDocument _document;

    internal PdfDocumentReader(string filePath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _stream = File.OpenRead(filePath);
        try
        {
            _document = PdfDocument.Open(_stream);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal int NumberOfPages => _document.NumberOfPages;

    // 空序列表示该页没有提取到正文，阅读提示与可搜索的逻辑行分开处理。
    internal IEnumerable<DocumentLine> ReadLines(int pageNumber, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var page = _document.GetPage(pageNumber);
        cancellationToken.ThrowIfCancellationRequested();
        if (page.Letters.Count == 0)
        {
            yield break;
        }

        var words = page.GetWords(NearestNeighbourWordExtractor.Instance);
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
        cancellationToken.ThrowIfCancellationRequested();
        var ordered = blocks.Count > 1 ? UnsupervisedReadingOrderDetector.Instance.Get(blocks) : blocks;
        int number = 0;
        foreach (var block in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(block.Text))
            {
                continue;
            }

            foreach (var line in DocumentLine.Split(block.Text, pageNumber, number + 1, cancellationToken))
            {
                number = line.LineNumber;
                yield return line;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (number == 0)
        {
            string text = ContentOrderTextExtractor.GetText(page);
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(text))
            {
                foreach (var line in DocumentLine.Split(text, pageNumber, 1, cancellationToken))
                {
                    yield return line;
                }
            }
        }
    }

    internal IEnumerable<PdfBookmark> ReadBookmarks(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_document.TryGetBookmarks(out var bookmarks, allowContainerNode: true))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield break;
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var node in bookmarks.GetNodes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            // 外部文件和嵌入文件的目标页不属于当前文档。
            int? pageNumber = node switch
            {
                ExternalBookmarkNode or EmbeddedBookmarkNode => null,
                DocumentBookmarkNode destination => destination.PageNumber,
                _ => null
            };
            yield return new PdfBookmark(node.Title, node.Level, pageNumber);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    internal IEnumerable<PdfImage> ReadImages(int pageNumber, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var page = _document.GetPage(pageNumber);
        cancellationToken.ThrowIfCancellationRequested();
        int index = 0;
        foreach (var image in page.GetImages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = DecodeImage(image, pageNumber, ++index);
            cancellationToken.ThrowIfCancellationRequested();
            yield return result;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static PdfImage DecodeImage(IPdfImage image, int pageNumber, int index)
    {
        var bounds = image.Bounds;
        try
        {
            if (image.TryGetPng(out var png))
            {
                return new PdfImage(pageNumber, index, bounds, ".png", png, null);
            }
        }
        catch (Exception ex) when (ex is PdfDocumentFormatException or CorruptCompressedDataException
                                       or InvalidDataException)
        {
            return new PdfImage(pageNumber, index, bounds, null, default, $"图片解码失败：{ex.Message}");
        }

        var dictionary = image.ImageDictionary.Data;
        if (!dictionary.TryGetValue("Filter", out var filter))
        {
            dictionary.TryGetValue("F", out filter);
        }

        if (filter is ArrayToken { Data.Count: 1 } filters)
        {
            filter = filters.Data[0];
        }

        if (filter is NameToken { Data: "DCTDecode" or "DCT" } && image.RawBytes is [0xff, 0xd8, 0xff, ..])
        {
            return new PdfImage(pageNumber, index, bounds, ".jpg", image.RawMemory, null);
        }

        return new PdfImage
        (
            pageNumber, index, bounds, null, default,
            $"PdfPig 无法转换为 PNG，也未识别到可直接导出的 JPEG 数据（Filter: {filter?.ToString() ?? "未指定"}）。"
        );
    }

    /// <summary>释放 PDF 及由阅读器持有的源文件流。</summary>
    public void Dispose()
    {
        try
        {
            _document?.Dispose();
        }
        finally
        {
            _stream.Dispose();
        }
    }
}

internal readonly record struct PdfBookmark(string Title, int Level, int? PageNumber);

internal readonly record struct PdfImage
(
    int PageNumber,
    int Index,
    PdfRectangle Bounds,
    string? Extension,
    ReadOnlyMemory<byte> Data,
    string? Error
);