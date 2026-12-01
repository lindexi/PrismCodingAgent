using System;
using System.Globalization;
using System.Linq;
using AgentLib.Tools;
#if USE_WPF
using System.Windows.Data;
#else
using Avalonia.Data.Converters;
#endif

namespace PrismCodingAgent.CodingShell.Converters;

/// <summary>将已记录的文件操作转换为差异预览。</summary>
public sealed class WorkspaceFileChangePreviewConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        WorkspaceFileChangeRecorder.Created created => new[] { new ReplacementDiff(string.Empty, string.Empty, created.Content) },
        WorkspaceFileChangeRecorder.Modified modified => modified.Changes.Select(change =>
            new ReplacementDiff(string.Empty, change.OldText, change.NewText)).ToArray(),
        WorkspaceFileChangeRecorder.Deleted deleted => new[] { new ReplacementDiff(string.Empty, deleted.Content, string.Empty) },
        _ => Array.Empty<ReplacementDiff>(),
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
