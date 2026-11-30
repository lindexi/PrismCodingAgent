using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
#if USE_WPF
using System.Windows.Data;
#else
using Avalonia.Data.Converters;
#endif

namespace PrismCodingAgent.CodingShell.Converters;

/// <summary>按请求顺序展示批量替换及其说明。</summary>
public sealed class MultiReplaceStringInFileConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var input = value as string;
        using var document = FileToolJson.Parse(input);
        var batch = document is not null && document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("replacements", out var operations)
            ? ReadBatch(operations, FileToolJson.ReadString(document.RootElement, "explanation"))
            : null;
        if (batch is null && input is not null)
        {
            batch = ReadFormattedArguments(input);
        }
        return batch ?? new MultiReplaceStringInFilePreview([], null, input);
    }

    private static MultiReplaceStringInFilePreview? ReadFormattedArguments(string input)
    {
        const string explanationPrefix = "explanation: ";
        const string replacementsPrefix = "replacements: ";
        string operations;
        string? explanation = null;
        if (input.StartsWith(explanationPrefix, StringComparison.Ordinal))
        {
            int separator = input.LastIndexOf("\n" + replacementsPrefix, StringComparison.Ordinal);
            if (separator < 0)
            {
                return null;
            }

            explanation = input[explanationPrefix.Length..separator].TrimEnd('\r');
            operations = input[(separator + 1 + replacementsPrefix.Length)..];
        }
        else if (input.StartsWith(replacementsPrefix, StringComparison.Ordinal))
        {
            int separator = input.IndexOf("\n" + explanationPrefix, StringComparison.Ordinal);
            operations = separator < 0 ? input[replacementsPrefix.Length..] : input[replacementsPrefix.Length..separator];
            if (separator >= 0)
            {
                explanation = input[(separator + 1 + explanationPrefix.Length)..];
            }
        }
        else
        {
            return null;
        }

        using var document = FileToolJson.Parse(operations);
        return document is null ? null : ReadBatch(document.RootElement, explanation);
    }

    private static MultiReplaceStringInFilePreview? ReadBatch(JsonElement operations, string? explanation)
    {
        if (operations.ValueKind != JsonValueKind.Array || operations.GetArrayLength() == 0)
        {
            return null;
        }

        var diffs = new List<ReplacementDiff>(operations.GetArrayLength());
        foreach (var operation in operations.EnumerateArray())
        {
            if (ReplacementDiff.Read(operation) is not { } diff)
            {
                return null;
            }

            diffs.Add(diff with { Explanation = FileToolJson.ReadString(operation, "explanation", "Explanation") });
        }

        return new(diffs, explanation, null);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

internal sealed record MultiReplaceStringInFilePreview(IReadOnlyList<ReplacementDiff> Diffs, string? Explanation, string? RawText);
