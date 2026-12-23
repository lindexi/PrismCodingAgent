using System.Windows;
using System.Windows.Controls;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

internal partial class TokenUsageView : UserControl
{
    private bool HasResults => Results.Visibility == Visibility.Visible;
    private MainViewModel? MainModel => Window.GetWindow(this)?.DataContext as MainViewModel;

    private static void SetVisible(UIElement control, bool visible) =>
        control.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void InitializePanel()
    {
        UsagePanel.Expanded += async (_, _) => await ExpandAsync();
        UsagePanel.Collapsed += (_, _) => Clear();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Close(); };
    }
}
