using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentLib.Logging;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Usage;
using PrismCodingAgent.CodingShell.ViewModels;
#if USE_AVALONIA
using Avalonia;
#else
using System.Windows;
#endif

namespace PrismCodingAgent.CodingShell.Views;

internal sealed record UsagePeriod(string Label, string Value);
internal sealed record UsageRank(string Label, string Value, double Fraction, string Details, TokenRow[] Rows);

internal partial class TokenUsageView
{
    private CancellationTokenSource? _loading;
    private TokenRow[] _rows = [];
    private DateTime[] _starts = [];
    private int _failed;
    private bool IsChat => DataContext is ChatViewModel;

    /// <summary>查看已保存会话或当前聊天的消息用量。</summary>
    public TokenUsageView()
    {
        InitializeComponent();
        InitializePanel();
        Refresh.Click += async (_, _) => await LoadAsync(_starts.Length == 4, Periods.SelectedIndex);
        LoadMonth.Click += async (_, _) => await LoadAsync(true, 3);
        Periods.SelectionChanged += (_, _) => ShowResults();
        ViewSelector.SelectionChanged += (_, _) => ShowResults();
        Ranking.SelectionChanged += (_, _) => ShowSelectedSession();
        DataContextChanged += (_, _) => Close();
    }

    private async Task ExpandAsync()
    {
        Lang.Current.PropertyChanged += OnLanguageChanged;
        await LoadAsync(false, 1);
    }

    internal void Close() => UsagePanel.IsExpanded = false;

    private void Clear()
    {
        Lang.Current.PropertyChanged -= OnLanguageChanged;
        _loading?.Cancel();
        _loading = null;
        _starts = [];
        _rows = [];
        _failed = 0;
        SetVisible(Results, false);
        Ranking.ItemsSource = null;
        Chart.Show([], 0);
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_loading is not null) Status.Text = Lang.Current.TokenUsage.Loading;
        else if (_failed < 0) Status.Text = Lang.Current.TokenUsage.Failed;
        else Present(Periods.SelectedIndex, ViewSelector.SelectedIndex);
    }

    private async Task LoadAsync(bool includeMonth, int selectedPeriod)
    {
        int mode = HasResults ? ViewSelector.SelectedIndex : 0;
        SetVisible(Progress, false);
        Refresh.IsEnabled = LoadMonth.IsEnabled = Results.IsEnabled = true;
        SetVisible(LoadMonth, !IsChat && _starts.Length != 4);
        SetVisible(Periods, !IsChat);
        if (DataContext is ChatViewModel chat)
        {
            _rows = TokenUsageStatistics.Replies(chat.Messages.OfType<MessageItemViewModel>().Select(item => item.Message))
                .Select(m => new TokenRow(m.CreatedTime.LocalDateTime, TokenAmounts.From(m.TotalUsageDetails!),
                    chat.CurrentSessionId, string.Empty, null, null)).ToArray();
        }
        else
        {
            if (MainModel?.ActiveWorkTask.Runtime is not { } runtime)
            {
                Status.Text = Lang.Current.TokenUsage.Empty;
                return;
            }
            var directory = runtime.Paths.SessionDirectory.FullName;
            var logger = (Application.Current as App)?.ProcessLogger;
            var now = DateTime.Now;
            var starts = TokenUsageStatistics.PeriodStarts(now, includeMonth);
            var start = starts.Min();
            using var source = new CancellationTokenSource();
            _loading = source;
            Refresh.IsEnabled = LoadMonth.IsEnabled = Results.IsEnabled = false;
            Status.Text = Lang.Current.TokenUsage.Loading;
            Progress.Value = 0;
            var progress = new Progress<(int Completed, int Count)>(p =>
            {
                if (_loading != source) return;
                SetVisible(Progress, true);
                Progress.Maximum = p.Count;
                Progress.Value = p.Completed;
                Status.Text = $"{Lang.Current.TokenUsage.Loading} {p.Completed} / {p.Count}";
            });
            try
            {
                var result = await Task.Run(() => TokenUsageStatistics.ReadAsync(directory, start, now, logger, progress, source.Token), source.Token);
                if (source.IsCancellationRequested) return;
                _starts = starts;
                SetVisible(LoadMonth, !includeMonth);
                _rows = result.Rows;
                _failed = result.Failed;
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error) when (TokenUsageStatistics.IsReadError(error))
            {
                if (!source.IsCancellationRequested)
                {
                    _failed = -1;
                    Status.Text = Lang.Current.TokenUsage.Failed;
                    SetVisible(Results, false);
                }
                await logger.TryLogDiagnosticAsync("[TokenUsage][Load]", $"SessionDirectory={directory}", error);
                return;
            }
            finally
            {
                if (_loading == source)
                {
                    _loading = null;
                    Refresh.IsEnabled = LoadMonth.IsEnabled = Results.IsEnabled = true;
                    SetVisible(Progress, false);
                }
            }
        }
        Present(selectedPeriod, mode);
    }

    private void Present(int selectedPeriod, int mode)
    {
        SetVisible(Results, false);
        Status.Text = _failed > 0 ? $"{Lang.Current.TokenUsage.Incomplete} ({_failed})" : _rows.Length == 0 ? Lang.Current.TokenUsage.Empty :
            IsChat ? $"{Lang.Current.TokenUsage.Replies} · {_rows.Length:N0}" : Lang.Current.TokenUsage.Source;
        if (IsChat)
        {
            if (_rows.Length == 0) return;
            ViewSelector.ItemsSource = new[] { Lang.Current.TokenUsage.Replies, Lang.Current.TokenUsage.Cumulative, Lang.Current.TokenUsage.HitRate };
        }
        else
        {
            if (_starts.Length == 0) return;
            var labels = new[] { Lang.Current.TokenUsage.Hour, Lang.Current.TokenUsage.Today, Lang.Current.TokenUsage.Week, Lang.Current.TokenUsage.Month };
            Periods.ItemsSource = _starts.Select((start, index) => new UsagePeriod(labels[index],
                TokenAmounts.Compact(TokenAmounts.Sum(_rows.Where(row => row.Time >= start)).Total ?? 0))).ToArray();
            Periods.SelectedIndex = selectedPeriod < 0 ? 1 : selectedPeriod;
            ViewSelector.ItemsSource = new[] { Lang.Current.TokenUsage.Trend, Lang.Current.TokenUsage.Sessions, Lang.Current.TokenUsage.Tasks };
        }
        ViewSelector.SelectedIndex = Math.Max(0, mode);
        SetVisible(Results, true);
        ShowResults();
    }

    private void ShowResults()
    {
        if (!HasResults || ViewSelector.SelectedIndex < 0) return;
        var mode = ViewSelector.SelectedIndex;
        var rows = _rows;
        if (!IsChat)
        {
            if (Periods.SelectedIndex < 0) return;
            var start = _starts[Periods.SelectedIndex];
            rows = _rows.Where(row => row.Time >= start).ToArray();
        }
        var total = TokenAmounts.Sum(rows);
        Summary.Text = rows.Length == 0 ? Lang.Current.TokenUsage.Empty : total.Describe();
        bool ranking = !IsChat && mode != 0 && rows.Length > 0;
        SetVisible(Ranking, ranking);
        Ranking.ItemsSource = null;
        SetVisible(Chart, !ranking && rows.Length > 0);
        SetVisible(DetailTitle, false);
        SetVisible(Legend, rows.Length > 0 && mode == 0);
        SetVisible(UnknownLegend, total.Unknown > 0);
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
                    var label = mode == 1 ? last.Title : last.TaskName ?? Lang.Current.TokenUsage.Unassigned;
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
        SetVisible(DetailTitle, rank is not null);
        SetVisible(Chart, rank is not null);
        SetVisible(Legend, rank is not null);
        if (rank is null) return;
        DetailTitle.Text = rank.Label;
        ShowReplies(rank.Rows, 0);
    }

    private void ShowReplies(IEnumerable<TokenRow> rows, int mode) => Chart.Show(rows.Select(row =>
        (row.Time.ToString("MM/dd HH:mm"), row.Amounts)).ToArray(), mode);
}
