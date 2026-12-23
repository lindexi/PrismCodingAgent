using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentLib.Logging;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Usage;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

internal sealed record UsagePeriod(string Label, string Value);
internal sealed record UsageRank(string Label, string Value, double Fraction, string Details, TokenRow[] Rows);

internal partial class TokenUsageView : UserControl
{
    private CancellationTokenSource? _loading;
    private TokenRow[] _rows = [];
    private DateTime[] _starts = [];
    private bool IsChat => DataContext is ChatViewModel;

    /// <summary>查看已保存会话或当前聊天的消息用量。</summary>
    public TokenUsageView()
    {
        InitializeComponent();
        UsagePanel.PropertyChanged += async (_, change) =>
        {
            if (change.Property != Expander.IsExpandedProperty) return;
            if (UsagePanel.IsExpanded) await LoadAsync();
            else Clear();
        };
        Refresh.Click += async (_, _) => await LoadAsync(_starts.Length == 4, Periods.SelectedIndex);
        LoadMonth.Click += async (_, _) => await LoadAsync(true, 3);
        Periods.SelectionChanged += (_, _) => ShowResults();
        ViewSelector.SelectionChanged += (_, _) => ShowResults();
        Ranking.SelectionChanged += (_, _) => ShowSelectedSession();
        DetachedFromVisualTree += (_, _) => UsagePanel.IsExpanded = false;
        DataContextChanged += (_, _) => UsagePanel.IsExpanded = false;
    }

    internal void Close() => UsagePanel.IsExpanded = false;

    private void Clear()
    {
        _loading?.Cancel();
        _starts = [];
        _rows = [];
        Results.IsVisible = false;
        Ranking.ItemsSource = null;
        Chart.Show([], 0);
    }

    private async Task LoadAsync(bool includeMonth = false, int selectedPeriod = 1)
    {
        LoadMonth.IsVisible = !IsChat && _starts.Length != 4;
        var text = Lang.Current;
        Status.Text = text.TokenEmpty;
        Refresh.IsEnabled = true;
        Progress.IsVisible = false;
        Periods.IsVisible = !IsChat;
        if (DataContext is ChatViewModel chat)
        {
            _rows = TokenUsageStatistics.Replies(chat.Messages.OfType<MessageItemViewModel>().Select(item => item.Message))
                .Select(m => new TokenRow(m.CreatedTime.LocalDateTime, TokenAmounts.From(m.TotalUsageDetails!),
                    chat.CurrentSessionId, string.Empty, null, null)).ToArray();
            Results.IsVisible = false;
            if (_rows.Length == 0) return;
            Status.Text = $"{text.TokenReplies} · {_rows.Length:N0}";
            ViewSelector.ItemsSource = new[] { text.TokenReplies, text.TokenCumulative, text.TokenHitRate };
        }
        else
        {
            var main = this.FindAncestorOfType<MainView>()?.DataContext as MainViewModel;
            if (main?.ActiveWorkTask.Runtime is not { } runtime) return;
            var directory = runtime.Paths.SessionDirectory.FullName;
            var logger = (Application.Current as App)?.ProcessLogger;
            var now = DateTime.Now;
            var starts = TokenUsageStatistics.PeriodStarts(now, includeMonth);
            var start = starts.Min();
            LoadMonth.IsEnabled = Results.IsEnabled = false;
            using var source = new CancellationTokenSource();
            _loading = source;
            Refresh.IsEnabled = false;
            Status.Text = text.TokenLoading;
            Progress.Value = 0;
            var progress = new Progress<(int Completed, int Count)>(p =>
            {
                if (_loading != source) return;
                Progress.IsVisible = true;
                Progress.Maximum = p.Count;
                Progress.Value = p.Completed;
                Status.Text = $"{text.TokenLoading} {p.Completed} / {p.Count}";
            });
            try
            {
                var result = await Task.Run(() => TokenUsageStatistics.ReadAsync(directory, start, now, logger, progress, source.Token), source.Token);
                if (source.IsCancellationRequested) return;
                Results.IsVisible = false;
                _starts = starts;
                LoadMonth.IsVisible = !includeMonth;
                _rows = result.Rows;
                Status.Text = result.Failed > 0 ? $"{text.TokenIncomplete} ({result.Failed})" :
                    _rows.Length == 0 ? text.TokenEmpty : text.TokenSource;
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error) when (TokenUsageStatistics.IsReadError(error))
            {
                if (!source.IsCancellationRequested) Status.Text = text.TokenFailed;
                await logger.TryLogDiagnosticAsync("[TokenUsage][Load]", $"SessionDirectory={directory}", error);
                return;
            }
            finally
            {
                if (_loading == source)
                {
                    _loading = null;
                    Refresh.IsEnabled = true;
                    LoadMonth.IsEnabled = Results.IsEnabled = true;
                    Progress.IsVisible = false;
                }
            }
            var labels = new[] { "最近 1 小时", text.TokenToday, text.TokenWeek, text.TokenMonth };
            Periods.ItemsSource = _starts.Select((start, index) => new UsagePeriod(labels[index],
                TokenAmounts.Compact(TokenAmounts.Sum(_rows.Where(row => row.Time >= start)).Total ?? 0))).ToArray();
            Periods.SelectedIndex = selectedPeriod < 0 ? 1 : selectedPeriod;
            ViewSelector.ItemsSource = new[] { text.TokenTrend, text.TokenSessions, text.TokenTasks };
        }
        ViewSelector.SelectedIndex = 0;
        Results.IsVisible = true;
        ShowResults();
    }

    private void ShowResults()
    {
        if (!Results.IsVisible || ViewSelector.SelectedIndex < 0) return;
        var mode = ViewSelector.SelectedIndex;
        var rows = _rows;
        if (!IsChat)
        {
            if (Periods.SelectedIndex < 0) return;
            var start = _starts[Periods.SelectedIndex];
            rows = _rows.Where(row => row.Time >= start).ToArray();
        }
        var total = TokenAmounts.Sum(rows);
        Summary.Text = rows.Length == 0 ? Lang.Current.TokenEmpty : total.Describe();
        Ranking.IsVisible = !IsChat && mode != 0 && rows.Length > 0;
        Ranking.ItemsSource = null;
        Chart.IsVisible = !Ranking.IsVisible && rows.Length > 0;
        DetailTitle.IsVisible = false;
        Legend.IsVisible = Chart.IsVisible && mode == 0;
        UnknownLegend.IsVisible = total.Unknown > 0;
        if (rows.Length == 0) return;
        if (IsChat)
        {
            ShowReplies(rows, mode);
        }
        else if (mode == 0)
        {
            var start = _starts[Periods.SelectedIndex];
            var (count, minutes) = Periods.SelectedIndex switch
            {
                0 => (12, 5),
                1 => (24, 60),
                2 => (7, 1440),
                _ => (DateTime.DaysInMonth(start.Year, start.Month), 1440)
            };
            var groups = rows.ToLookup(row => (int)(row.Time - start).TotalMinutes / minutes);
            Chart.Show(Enumerable.Range(0, count).Select(i =>
                (start.AddMinutes(i * minutes).ToString(minutes < 1440 ? "HH:mm" : "MM/dd"), TokenAmounts.Sum(groups[i]))).ToArray(), 0);
        }
        else
        {
            Ranking.ItemsSource = rows.GroupBy(row => mode == 1 ? row.SessionId : row.TaskId)
                .Select(group =>
                {
                    var last = group.Last();
                    var label = mode == 1 ? last.Title : last.TaskName ?? Lang.Current.TokenUnassigned;
                    var amounts = TokenAmounts.Sum(group);
                    double fraction = total.Total > 0 ? (amounts.Total ?? 0) / (double)total.Total.Value : 0;
                    return new UsageRank(label, $"{TokenAmounts.Compact(amounts.Total)}  ·  {fraction:P1}", fraction,
                        $"{label}\n{amounts.Describe()}", group.ToArray());
                }).OrderByDescending(rank => rank.Fraction).ToArray();
        }
    }

    private void ShowSelectedSession()
    {
        if (ViewSelector.SelectedIndex != 1 || IsChat) return;
        var rank = Ranking.SelectedItem as UsageRank;
        DetailTitle.IsVisible = Chart.IsVisible = Legend.IsVisible = rank is not null;
        if (rank is null) return;
        DetailTitle.Text = rank.Label;
        ShowReplies(rank.Rows, 0);
    }

    private void ShowReplies(IEnumerable<TokenRow> rows, int mode) => Chart.Show(rows.Select(row =>
        (row.Time.ToString("MM/dd HH:mm"), row.Amounts)).ToArray(), mode);
}
