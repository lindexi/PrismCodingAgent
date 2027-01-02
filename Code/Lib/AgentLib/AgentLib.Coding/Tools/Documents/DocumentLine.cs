namespace AgentLib.Coding.Tools.Documents;

internal readonly record struct DocumentLine(int? PageNumber, int LineNumber, string Text, int? HeadingLevel = null)
{
    internal const int MaxCharacters = 4000;

    internal static IEnumerable<DocumentLine> Split
    (
        string text, int? pageNumber, int firstLineNumber,
        CancellationToken cancellationToken, int? headingLevel = null
    )
    {
        int start = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (length, consumed) = NextSegment(text.AsSpan(start));
            yield return new DocumentLine(pageNumber, firstLineNumber++, text.Substring(start, length), headingLevel);
            if (start + length == text.Length)
            {
                yield break;
            }

            start += consumed;
            headingLevel = null;
        }
    }

    internal static (int Length, int Consumed) NextSegment(ReadOnlySpan<char> text)
    {
        int newline = text[..Math.Min(text.Length, MaxCharacters + 1)].IndexOfAny('\r', '\n');
        if (newline >= 0)
        {
            return (newline, newline + (text[newline..].StartsWith("\r\n") ? 2 : 1));
        }

        int length = Math.Min(text.Length, MaxCharacters);
        if (length < text.Length && char.IsSurrogatePair(text[length - 1], text[length]))
        {
            length--;
        }

        return (length, length);
    }
}