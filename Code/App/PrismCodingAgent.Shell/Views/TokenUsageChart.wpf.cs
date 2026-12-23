using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PrismCodingAgent.CodingShell.Views;

internal sealed partial class TokenUsageChart : FrameworkElement
{
    private static readonly Typeface AxisTypeface = new(SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private readonly TextBlock _tipText = new() { MaxWidth = 420, TextWrapping = TextWrapping.Wrap };
    private readonly ToolTip _tip;

    /// <summary>供 XAML 创建图表实例。</summary>
    public TokenUsageChart()
    {
        _tip = new ToolTip { Content = _tipText, PlacementTarget = this, Placement = PlacementMode.Relative };
        Unloaded += (_, _) => SetHovered(-1);
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        DrawChart(context, RenderSize);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    private static Brush CreateBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private static Pen CreatePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    private FormattedText Format(string text) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, AxisTypeface, 11, Axis,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var position = e.GetPosition(this);
        SetHovered(GetPointIndex(position), position);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHovered(-1);
    }

    private void SetHovered(int index, Point position = default)
    {
        if (_hovered == index)
            return;

        _hovered = index;
        if (index < 0)
        {
            _tip.IsOpen = false;
            return;
        }

        _tipText.Text = GetTipText(index);
        _tip.HorizontalOffset = position.X;
        _tip.VerticalOffset = position.Y + 16;
        _tip.IsOpen = true;
    }
}
