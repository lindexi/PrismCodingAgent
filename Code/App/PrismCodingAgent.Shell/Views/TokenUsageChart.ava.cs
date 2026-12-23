using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Usage;

namespace PrismCodingAgent.CodingShell.Views;

internal sealed class TokenUsageChart : Control
{
    private static readonly IBrush Cached = Brush.Parse("#5398DE");
    private static readonly IBrush Uncached = Brush.Parse("#5464BE");
    private static readonly IBrush Unknown = Brush.Parse("#9AA6B8");
    private static readonly IBrush Output = Brush.Parse("#27A588");
    private static readonly IBrush Axis = Brush.Parse("#808CA0");
    private static readonly Pen GridPen = new(Brush.Parse("#409AA6B8"));
    private static readonly Pen CumulativePen = new(Uncached, 2);
    private static readonly Pen RatePen = new(Cached, 2);

    private readonly TextBlock _tip = new() { MaxWidth = 420, TextWrapping = TextWrapping.Wrap };
    private (string Label, TokenAmounts Amounts, long Cumulative, long UnknownInput)[] _points = [];
    private int _mode;
    private int _hovered = -1;
    private long _maximum;
    private Rect _plot;

    internal void Show(IReadOnlyList<(string Label, TokenAmounts Amounts)> points, int mode)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentOutOfRangeException.ThrowIfNegative(mode);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mode, 2);

        SetHovered(-1);
        _plot = default;
        _mode = mode;
        _maximum = 1;
        _points = new (string, TokenAmounts, long, long)[points.Count];
        long cumulative = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var (label, amounts) = points[i];
            var known = (amounts.Cached ?? 0) + amounts.Uncached + (amounts.Output ?? 0);
            var split = known + amounts.Unknown;
            var total = amounts.Total ?? split;
            cumulative += total;
            // 只有总量时，用灰色保留柱高，不推断缓存命中情况。
            var unknown = split == 0 ? total : amounts.Unknown;
            _points[i] = (label, amounts, cumulative, unknown);
            if (mode == 0)
                _maximum = Math.Max(_maximum, known + unknown);
        }

        if (mode == 1)
            _maximum = Math.Max(1, cumulative);
        InvalidateVisual();
    }

    /// <summary>绘制坐标轴和当前模式的数据序列。</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        _plot = default;
        if (_points.Length == 0 || Bounds.Height <= 36)
            return;

        var ticks = _mode == 2 ? 4 : (int)Math.Min(4, _maximum);
        var labels = new FormattedText[ticks + 1];
        double left = 0;
        for (var i = 0; i <= ticks; i++)
        {
            var value = (long)Math.Round((decimal)_maximum * i / ticks);
            labels[i] = Format(_mode == 2 ? $"{i * 25}%" : TokenAmounts.Compact(value));
            left = Math.Max(left, labels[i].Width + 8);
        }

        if (Bounds.Width <= left + 10)
            return;

        _plot = new Rect(left, 10, Bounds.Width - left - 8, Bounds.Height - 36);
        context.DrawRectangle(Brushes.Transparent, null, _plot);
        for (var i = 0; i <= ticks; i++)
        {
            var y = _plot.Bottom - _plot.Height * i / ticks;
            var label = labels[i];
            context.DrawText(label, new Point(left - label.Width - 6, y - label.Height / 2));
            context.DrawLine(GridPen, new Point(left, y), new Point(_plot.Right, y));
        }

        var step = _plot.Width / _points.Length;
        var stride = Math.Max(1, (int)Math.Ceiling(72 / step));
        var pen = _mode == 2 ? RatePen : CumulativePen;
        Point? previous = null;
        double labelRight = 0;
        for (var i = 0; i < _points.Length; i++)
        {
            var (label, amounts, cumulative, unknown) = _points[i];
            var x = left + (i + 0.5) * step;
            if (i % stride == 0)
            {
                var text = Format(label);
                var start = Math.Min(x - text.Width / 2, Bounds.Width - text.Width);
                if (start >= labelRight)
                {
                    context.DrawText(text, new Point(start, _plot.Bottom + 5));
                    labelRight = start + text.Width + 8;
                }
            }

            if (_mode == 0)
            {
                var width = Math.Clamp(step * 0.74, 1, 36);
                var bottom = _plot.Bottom;
                DrawSegment(amounts.Cached ?? 0, Cached);
                DrawSegment(amounts.Uncached, Uncached);
                DrawSegment(unknown, Unknown);
                DrawSegment(amounts.Output ?? 0, Output);

                void DrawSegment(long count, IBrush brush)
                {
                    if (count <= 0)
                        return;
                    var height = _plot.Height * count / _maximum;
                    bottom -= height;
                    context.DrawRectangle(brush, null, new Rect(x - width / 2, bottom, width, height));
                }
                continue;
            }

            double? ratio = _mode == 1 ? (double)cumulative / _maximum : amounts.HitRate;
            if (ratio is null)
            {
                previous = null;
                continue;
            }

            var point = new Point(x, _plot.Bottom - _plot.Height * ratio.Value);
            if (previous is { } last)
                context.DrawLine(pen, last, point);
            if (previous is null || step >= 8)
                context.DrawEllipse(pen.Brush, null, point, 2.5, 2.5);
            previous = point;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_plot.Width <= 0 || !_plot.Contains(position))
        {
            SetHovered(-1);
            return;
        }

        var index = (int)((position.X - _plot.Left) / _plot.Width * _points.Length);
        SetHovered(Math.Min(index, _points.Length - 1));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHovered(-1);
    }

    private void SetHovered(int index)
    {
        if (_hovered == index)
            return;

        _hovered = index;
        if (index < 0)
        {
            ToolTip.SetIsOpen(this, false);
            ToolTip.SetTip(this, null);
            return;
        }

        var (label, amounts, cumulative, _) = _points[index];
        _tip.Text = $"{label}\n{amounts.Describe()}\n{Lang.Current.TokenCumulative}: {TokenAmounts.Compact(cumulative)}";
        ToolTip.SetTip(this, _tip);
        ToolTip.SetIsOpen(this, true);
    }

    private static FormattedText Format(string text) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Axis);
}
