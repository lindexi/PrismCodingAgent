using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace PrismCodingAgent.CodingShell.Views;

internal sealed partial class TokenUsageChart : Control
{
    private readonly TextBlock _tip = new() { MaxWidth = 420, TextWrapping = TextWrapping.Wrap };

    /// <summary>绘制坐标轴和当前模式的数据序列。</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        DrawChart(context, Bounds.Size);
    }

    private static IBrush CreateBrush(string color) => Brush.Parse(color);

    private static Pen CreatePen(IBrush brush, double thickness) => new(brush, thickness);

    private static FormattedText Format(string text) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Axis);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SetHovered(GetPointIndex(e.GetPosition(this)));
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

        _tip.Text = GetTipText(index);
        ToolTip.SetTip(this, _tip);
        ToolTip.SetIsOpen(this, true);
    }
}
