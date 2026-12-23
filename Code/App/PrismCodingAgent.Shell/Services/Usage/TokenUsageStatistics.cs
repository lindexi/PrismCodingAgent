using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using AgentLib.Logging;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.Services.Usage;

internal readonly record struct TokenAmounts(long? Total, long? Input, long? Output, long? Cached, long? Reasoning, long Unknown)
{
    internal long Uncached => Math.Max(0, (Input ?? 0) - Unknown - (Cached ?? 0));
    internal double? HitRate => Input - Unknown > 0 ? (double?)Cached / (Input - Unknown) : null;

    internal static TokenAmounts From(UsageDetails usage) => new(
        usage.TotalTokenCount ?? usage.InputTokenCount + usage.OutputTokenCount,
        usage.InputTokenCount, usage.OutputTokenCount, usage.CachedInputTokenCount, usage.ReasoningTokenCount,
        usage.CachedInputTokenCount is null ? usage.InputTokenCount ?? 0 : 0);

    internal static TokenAmounts Sum(IEnumerable<TokenRow> rows)
    {
        static long? Add(long? a, long? b) => a is null ? b : a + (b ?? 0);
        TokenAmounts sum = default;
        foreach (var row in rows)
        {
            var value = row.Amounts;
            sum = new(Add(sum.Total, value.Total), Add(sum.Input, value.Input), Add(sum.Output, value.Output),
                Add(sum.Cached, value.Cached), Add(sum.Reasoning, value.Reasoning), sum.Unknown + value.Unknown);
        }
        return sum;
    }

    internal static string Compact(long? value) => value switch
    {
        null => "—",
        >= 1_000_000 => $"{value / 1e6:0.##}M",
        >= 1_000 => $"{value / 1e3:0.##}K",
        _ => value.ToString() ?? "—"
    };

    internal string Describe()
    {
        return string.Join("  ·  ", Lang.Format(Lang.Current.Chat.Usage.Total, Compact(Total)), Lang.Format(Lang.Current.Chat.Usage.Input, Compact(Input)),
            Lang.Format(Lang.Current.Chat.Usage.Cached, Compact(Cached)), Lang.Format(Lang.Current.Chat.Usage.Output, Compact(Output)),
            Lang.Format(Lang.Current.Chat.Usage.Reasoning, Compact(Reasoning)), $"{Lang.Current.TokenUsage.HitRate} {HitRate?.ToString("P1") ?? "—"}");
    }
}

internal sealed record TokenRow(DateTime Time, TokenAmounts Amounts, Guid SessionId, string Title, Guid? TaskId, string? TaskName);

internal static class TokenUsageStatistics
{
    internal static DateTime[] PeriodStarts(DateTime now, bool includeMonth)
    {
        var today = now.Date;
        var hour = now.AddHours(-1);
        var monday = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
        return includeMonth ? [hour, today, monday, today.AddDays(1 - today.Day)] : [hour, today, monday];
    }

    internal static IEnumerable<CopilotChatMessage> Replies(IEnumerable<CopilotChatMessage> messages) =>
        messages.Where(message => message.Role == ChatRole.Assistant && !message.IsPresetInfo && message.TotalUsageDetails is not null);

    internal static async Task<(TokenRow[] Rows, int Failed)> ReadAsync(string directory, DateTime start, DateTime end,
        ISessionCopilotChatLogger? logger, IProgress<(int Completed, int Count)> progress, CancellationToken cancellationToken)
    {
        var store = new FileCopilotChatSessionStore(directory, diagnosticLogger: logger);
        var sessions = (await store.ListSessionsAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.UpdatedTime is null || s.UpdatedTime.Value.LocalDateTime >= start)
            .OrderBy(s => s.StartedTime).ThenBy(s => s.SessionId).ToArray();
        var rows = new List<TokenRow>();
        var seen = new HashSet<SessionSnapshotId>();
        int failed = 0;
        for (int i = 0; i < sessions.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var session = sessions[i];
            try
            {
                var data = await store.LoadSessionAsync(session.SessionId, cancellationToken).ConfigureAwait(false);
                foreach (var message in Replies(data.Entries.OfType<CopilotChatMessage>()))
                {
                    var time = message.CreatedTime.LocalDateTime;
                    if (time < start || time >= end) continue;
                    // 快照复制保留消息标识，优先归入最早创建的存档。
                    if (!seen.Add(message.SessionSnapshotId)) continue;
                    rows.Add(new(time, TokenAmounts.From(message.TotalUsageDetails!), session.SessionId, session.Title,
                        session.WorkTaskId, session.WorkTaskName));
                }
            }
            catch (Exception exception) when (IsReadError(exception))
            {
                failed++;
                await logger.TryLogDiagnosticAsync("[TokenUsage][Read]", $"SessionId={session.SessionId}", exception).ConfigureAwait(false);
            }
            if ((i + 1) % Math.Max(1, sessions.Length / 100) == 0 || i + 1 == sessions.Length)
                progress.Report((i + 1, sessions.Length));
        }
        return (rows.OrderBy(row => row.Time).ToArray(), failed);
    }

    internal static bool IsReadError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException
        or FormatException or XmlException or JsonException or InvalidOperationException or ArgumentException or NotSupportedException or OverflowException;
}
