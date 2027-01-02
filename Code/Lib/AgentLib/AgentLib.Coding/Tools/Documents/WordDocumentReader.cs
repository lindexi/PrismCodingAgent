using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using V = DocumentFormat.OpenXml.Vml;

namespace AgentLib.Coding.Tools.Documents;

internal static class WordDocumentReader
{
    internal static IEnumerable<DocumentLine> ReadLines
        (WordprocessingDocument document, CancellationToken cancellationToken)
    {
        foreach (var item in ReadContent(document, false, cancellationToken))
        {
            yield return item.Line;
        }
    }

    internal static IEnumerable<WordImage> ReadImages
        (WordprocessingDocument document, CancellationToken cancellationToken)
    {
        int index = 0;
        foreach (var item in ReadContent(document, true, cancellationToken))
        {
            if (item.Images is null)
            {
                continue;
            }

            foreach (var image in item.Images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new WordImage(++index, item.Line.LineNumber, image.Description, image.Part);
            }
        }
    }

    private static IEnumerable<(DocumentLine Line, List<ImagePosition>? Images)> ReadContent
    (
        WordprocessingDocument document, bool collectImages, CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var main = document.MainDocumentPart ?? throw new InvalidDataException("Word 文档缺少正文部件。");
        var styles = new ParagraphStyles(main, cancellationToken);
        int number = 0;
        foreach (var (part, label) in GetParts(main))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (label != null)
            {
                yield return (new DocumentLine(null, ++number, label), null);
            }

            var block = new TextBlock(part, collectImages, cancellationToken);
            foreach (var item in block.Read(styles, number))
            {
                number = item.Line.LineNumber;
                yield return item;
            }
        }
    }

    private static IEnumerable<(OpenXmlPart Part, string? Label)> GetParts(MainDocumentPart main)
    {
        yield return (main, null);
        foreach (var part in main.HeaderParts.OrderBy(p => p.Uri.OriginalString, StringComparer.Ordinal))
        {
            yield return (part, "【页眉】");
        }

        foreach (var part in main.FooterParts.OrderBy(p => p.Uri.OriginalString, StringComparer.Ordinal))
        {
            yield return (part, "【页脚】");
        }

        if (main.FootnotesPart is { } footnotes)
        {
            yield return (footnotes, "【脚注】");
        }

        if (main.EndnotesPart is { } endnotes)
        {
            yield return (endnotes, "【尾注】");
        }
    }

    private sealed record ImagePosition(long Offset, string Description, ImagePart Part);

    private sealed class TextBlock
    {
        private readonly OpenXmlPart _part;
        private readonly Queue<ImagePosition>? _images;
        private readonly CancellationToken _token;
        private readonly StringBuilder _text = new();
        private Dictionary<string, string>? _addresses;
        private long _offset;
        private int? _heading;

        internal TextBlock(OpenXmlPart part, bool collectImages, CancellationToken cancellationToken)
        {
            _part = part;
            _images = collectImages ? new Queue<ImagePosition>() : null;
            _token = cancellationToken;
        }

        internal IEnumerable<(DocumentLine Line, List<ImagePosition>? Images)> Read(ParagraphStyles styles, int number)
        {
            using var node = OpenXmlReader.Create(_part);
            string? link = null;
            string? description = null;
            int tableDepth = 0;
            int columns = 0;
            int rowStart = 0;
            bool firstRow = false;
            bool hasParagraph = false;
            bool inParagraph = false;

            while (node.Read())
            {
                _token.ThrowIfCancellationRequested();
                var type = node.ElementType;
                bool start = node.IsStartElement;

                // 第一种表示结束后，跳过同一 AlternateContent 中的其余表示。
                if (!start && (type == typeof(AlternateContentChoice) || type == typeof(AlternateContentFallback)))
                {
                    int branchDepth = node.Depth;
                    while (node.Read() && node.Depth >= branchDepth)
                    {
                        _token.ThrowIfCancellationRequested();
                    }

                    continue;
                }

                if (start && (type == typeof(Footnote) || type == typeof(Endnote))
                          && Attribute(node, "type") is not (null or "normal"))
                {
                    int noteDepth = node.Depth;
                    while (node.Read() && node.Depth > noteDepth)
                    {
                        _token.ThrowIfCancellationRequested();
                    }

                    continue;
                }

                if (type == typeof(Table))
                {
                    tableDepth += start ? 1 : -1;
                    if (start && tableDepth == 1)
                    {
                        firstRow = true;
                    }

                    continue;
                }

                if (type == typeof(TableRow) && tableDepth == 1)
                {
                    if (start)
                    {
                        rowStart = number;
                        columns = 0;
                        _text.Append('|');
                        continue;
                    }

                    // 超长行直接续写文本；只为单行表头生成完整的 Markdown 分隔线。
                    bool header = firstRow && rowStart == number && columns > 0;
                    do
                    {
                        yield return TakeLine(++number);
                    } while (_text.Length > 0);

                    if (header && columns <= (DocumentLine.MaxCharacters - 1) / " --- |".Length)
                    {
                        string divider = "|" + string.Concat(Enumerable.Repeat(" --- |", columns));
                        yield return (new DocumentLine(null, ++number, divider), null);
                    }

                    firstRow = false;
                    continue;
                }

                if (type == typeof(TableCell) && tableDepth == 1)
                {
                    if (start)
                    {
                        columns++;
                        hasParagraph = false;
                    }

                    _text.Append(start ? " " : " |");
                }
                else if (type == typeof(Paragraph))
                {
                    inParagraph = start;
                    if (start && tableDepth > 0)
                    {
                        if (hasParagraph)
                        {
                            _text.Append("<br>");
                        }

                        hasParagraph = true;
                    }

                    if (!start && tableDepth == 0)
                    {
                        do
                        {
                            yield return TakeLine(++number);
                        } while (_text.Length > 0);
                    }
                }
                else if (type == typeof(ParagraphProperties) && start && inParagraph)
                {
                    var properties = (ParagraphProperties?)node.LoadCurrentElement();
                    int? level = styles.AppendPrefix(_text, properties);
                    if (tableDepth == 0)
                    {
                        _heading = level;
                    }
                }
                else if (type == typeof(Text) && start)
                {
                    string value = node.GetText();
                    for (int i = 0; i < value.Length; i += DocumentLine.MaxCharacters)
                    {
                        _token.ThrowIfCancellationRequested();
                        int length = Math.Min(DocumentLine.MaxCharacters, value.Length - i);
                        if (tableDepth == 0)
                        {
                            _text.Append(value, i, length);
                        }
                        else
                        {
                            _text.Append(value.Substring(i, length).Replace("|", "\\|").ReplaceLineEndings("<br>"));
                        }

                        while (_text.Length > DocumentLine.MaxCharacters)
                        {
                            yield return TakeLine(++number);
                        }
                    }

                    continue;
                }
                else if (type == typeof(Hyperlink))
                {
                    if (start)
                    {
                        link = LinkAddress(node);
                        if (link != null)
                        {
                            _text.Append('[');
                        }
                    }
                    else if (link != null)
                    {
                        _text.Append("](").Append(link).Append(')');
                    }
                }
                else if (type == typeof(Drawing))
                {
                    description = null;
                }
                else if (!start)
                {
                    continue;
                }
                else if (node.LocalName is "docPr" or "cNvPr")
                {
                    description ??= Attribute(node, "descr") ?? Attribute(node, "title");
                }
                else if (type == typeof(A.Blip))
                {
                    AppendImage(Attribute(node, "embed"), description);
                }
                else if (type == typeof(V.ImageData))
                {
                    AppendImage(Attribute(node, "id"), Attribute(node, "title"));
                }
                else if (type == typeof(TabChar))
                {
                    _text.Append('\t');
                }
                else if (type == typeof(Break) || type == typeof(CarriageReturn))
                {
                    string separator = tableDepth == 0 ? "\n" : "<br>";
                    _text.Append(separator);
                    if (Attribute(node, "type") == "page")
                    {
                        _text.Append("【分页符】").Append(separator);
                    }
                }
                else if (type == typeof(Footnote))
                {
                    _text.Append($"[^脚注{Attribute(node, "id")}]: ");
                }
                else if (type == typeof(Endnote))
                {
                    _text.Append($"[^尾注{Attribute(node, "id")}]: ");
                }
                else if (type == typeof(FootnoteReference))
                {
                    _text.Append($"[^脚注{Attribute(node, "id")}]");
                }
                else if (type == typeof(EndnoteReference))
                {
                    _text.Append($"[^尾注{Attribute(node, "id")}]");
                }

                while (_text.Length > DocumentLine.MaxCharacters)
                {
                    yield return TakeLine(++number);
                }
            }
        }

        private (DocumentLine Line, List<ImagePosition>? Images) TakeLine(int number)
        {
            _token.ThrowIfCancellationRequested();
            string text = _text.ToString(0, Math.Min(_text.Length, DocumentLine.MaxCharacters + "\r\n".Length));
            var (length, consumed) = DocumentLine.NextSegment(text);
            var line = new DocumentLine(null, number, text[..length], _heading);
            _heading = null;
            _text.Remove(0, consumed);
            _offset += consumed;

            List<ImagePosition>? images = null;
            while (_images != null && _images.TryPeek(out var image) && image.Offset < _offset)
            {
                (images ??= new()).Add(_images.Dequeue());
            }

            return (line, images);
        }

        private string? LinkAddress(OpenXmlReader node)
        {
            string? uri = null;
            if (Attribute(node, "id") is { } id)
            {
                if (_addresses == null)
                {
                    _addresses = new();
                    foreach (var link in _part.HyperlinkRelationships)
                    {
                        _token.ThrowIfCancellationRequested();
                        _addresses[link.Id] = link.Uri.OriginalString;
                    }
                }

                _addresses.TryGetValue(id, out uri);
            }

            if (Attribute(node, "anchor") is { } anchor)
            {
                uri += "#" + anchor;
            }

            return uri;
        }

        private void AppendImage(string? id, string? description)
        {
            if (_images != null && id != null)
            {
                if (!_part.TryGetPartById(id, out var part) || part is not ImagePart image)
                {
                    throw new InvalidDataException($"Word 部件 {_part.Uri} 中的图片关系 {id} 未指向内嵌图片。");
                }

                _images.Enqueue(new ImagePosition(_offset + _text.Length, description ?? string.Empty, image));
            }

            _text.Append(id == null ? "【外链图片" : "【图片");
            if (!string.IsNullOrWhiteSpace(description))
            {
                _text.Append('：').Append(description);
            }

            _text.Append('】');
        }
    }

    private static string? Attribute
        (OpenXmlReader node, string name) => node.Attributes.FirstOrDefault(a => a.LocalName == name).Value;

    private sealed class ParagraphStyles
    {
        private readonly MainDocumentPart _main;
        private readonly CancellationToken _token;
        private Dictionary<string, Style>? _styles;
        private Dictionary<int, NumberingInstance>? _instances;
        private readonly Dictionary<int, AbstractNum> _definitions = new();
        private readonly Dictionary<(int Id, int Level), int> _counters = new();

        internal ParagraphStyles(MainDocumentPart main, CancellationToken token)
        {
            _main = main;
            _token = token;
        }

        internal int? AppendPrefix(StringBuilder text, ParagraphProperties? properties)
        {
            int? outline = properties?.OutlineLevel?.Val?.Value;
            var numbering = properties?.NumberingProperties;
            string? id = properties?.ParagraphStyleId?.Val?.Value;
            int? fallback = null;
            if (id != null)
            {
                _styles ??= ReadStyles();
            }

            for (int i = 0; id != null && _styles != null && i <= _styles.Count; i++)
            {
                _token.ThrowIfCancellationRequested();
                _styles.TryGetValue(id, out var style);
                var inherited = style?.StyleParagraphProperties;
                outline ??= inherited?.OutlineLevel?.Val?.Value;
                numbering ??= inherited?.NumberingProperties;
                fallback ??= Heading(id) ?? Heading(style?.StyleName?.Val?.Value);
                id = style?.BasedOn?.Val?.Value;
            }

            int? heading = outline == null ? fallback : outline is >= 0 and < 9 ? outline + 1 : null;
            if (heading is int depth)
            {
                text.Append('#', Math.Min(depth, 6)).Append(' ');
            }

            if (numbering?.NumberingId?.Val?.Value is > 0 and int numId)
            {
                AppendList(text, numId, numbering.NumberingLevelReference?.Val?.Value ?? 0);
            }

            return heading;
        }

        private Dictionary<string, Style> ReadStyles()
        {
            var result = new Dictionary<string, Style>();
            if (_main.StyleDefinitionsPart?.Styles is not { } styles)
            {
                return result;
            }

            foreach (var style in styles.Elements<Style>())
            {
                _token.ThrowIfCancellationRequested();
                if (style.StyleId?.Value is { } id)
                {
                    result[id] = style;
                }
            }

            return result;
        }

        private static int? Heading(string? name)
        {
            if (name is not [.., >= '1' and <= '9'])
            {
                return null;
            }

            string prefix = name[..^1].TrimEnd();
            return prefix.Equals("Heading", StringComparison.OrdinalIgnoreCase) || prefix == "标题"
                ? name[^1] - '0'
                : null;
        }

        private void ReadNumbering()
        {
            _instances = new();
            if (_main.NumberingDefinitionsPart?.Numbering is not { } numbering)
            {
                return;
            }

            foreach (var item in numbering)
            {
                _token.ThrowIfCancellationRequested();
                if (item is NumberingInstance instance && instance.NumberID?.Value is int key)
                {
                    _instances[key] = instance;
                }

                if (item is AbstractNum definition && definition.AbstractNumberId?.Value is int abstractId)
                {
                    _definitions[abstractId] = definition;
                }
            }
        }

        private void AppendList(StringBuilder text, int id, int level)
        {
            if (_instances == null)
            {
                ReadNumbering();
            }

            var num = _instances?.GetValueOrDefault(id);
            var abstractNum = num?.AbstractNumId?.Val?.Value is int numId
                ? _definitions.GetValueOrDefault(numId)
                : null;
            var replacement = num?.Elements<LevelOverride>().FirstOrDefault(n => n.LevelIndex?.Value == level);
            var format = replacement?.Level ?? abstractNum?.Elements<Level>().FirstOrDefault
                (n => n.LevelIndex?.Value == level);
            if (format?.NumberingFormat?.Val?.Value == NumberFormatValues.None)
            {
                return;
            }

            text.Append(' ', level * 2);
            for (int child = level + 1; child < 9; child++)
            {
                _counters.Remove((id, child));
            }

            if (format?.NumberingFormat?.Val?.Value == NumberFormatValues.Bullet || format == null)
            {
                text.Append("- ");
                return;
            }

            int number = _counters.TryGetValue
                ((id, level), out int previous)
                ? previous + 1
                : replacement?.StartOverrideNumberingValue?.Val?.Value ?? format.StartNumberingValue?.Val?.Value ?? 1;
            _counters[(id, level)] = number;
            text.Append(number).Append(". ");
        }
    }
}

internal sealed class WordImage
{
    private readonly ImagePart _part;

    internal WordImage(int index, int lineNumber, string description, ImagePart part)
    {
        Index = index;
        LineNumber = lineNumber;
        Description = description;
        _part = part;
    }

    internal int Index { get; }
    internal int LineNumber { get; }
    internal string Description { get; }
    internal string Extension => Path.GetExtension(_part.Uri.OriginalString);

    internal async Task CopyToAsync(Stream destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var source = _part.GetStream(FileMode.Open, FileAccess.Read);
        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
    }
}