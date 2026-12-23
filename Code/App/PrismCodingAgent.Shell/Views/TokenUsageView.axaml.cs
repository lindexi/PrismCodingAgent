using Avalonia.Controls;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

internal partial class TokenUsageView : UserControl
{
    private bool HasResults => Results.IsVisible;
    private MainViewModel? MainModel => this.FindAncestorOfType<MainView>()?.DataContext as MainViewModel;

    private static void SetVisible(Control control, bool visible) => control.IsVisible = visible;

    private void InitializePanel()
    {
        UsagePanel.PropertyChanged += async (_, change) =>
        {
            if (change.Property != Expander.IsExpandedProperty) return;
            if (UsagePanel.IsExpanded) await ExpandAsync();
            else Clear();
        };
        DetachedFromVisualTree += (_, _) => Close();
    }
}
