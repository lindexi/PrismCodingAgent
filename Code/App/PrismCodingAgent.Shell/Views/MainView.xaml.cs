using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

internal partial class MainView : Grid
{
    /// <summary>初始化任务导航、会话和设置视图。</summary>
    public MainView()
    {
        InitializeComponent();
        ChatComposer.FavoritePromptsRequested += OnFavoritePromptsRequestedAsync;
        FavoritePromptsPanel.CloseRequested += (_, _) => CloseFavoritePrompts();
        FavoritePromptsPanel.PromptApplied += OnFavoritePromptApplied;
    }

    internal ResourceDictionary MessageResources => ChatMessages.Resources;

    internal void RegisterWindowNames(Window window)
    {
        // Preserve Window.FindName callers without merging the views' XAML name scopes.
        RegisterNames(window, this, this);
        RegisterNames(window, ChatMessages, ChatMessages);
    }

    private static void RegisterNames(Window window, FrameworkElement scope, FrameworkElement parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>())
        {
            if (!string.IsNullOrEmpty(child.Name) && ReferenceEquals(scope.FindName(child.Name), child))
            {
                window.RegisterName(child.Name, child);
            }

            if (NameScope.GetNameScope(child) is null)
            {
                RegisterNames(window, scope, child);
            }
        }
    }

    private async void OnFavoritePromptsRequestedAsync(object? sender, EventArgs e)
    {
        if (DataContext is not MainViewModel { IsChatOpen: true, PromptsFile: { } file } model) return;
        model.ChatViewModel.IsChatSettingsOpen = false;
        await FavoritePromptsPanel.OpenAsync(file.FullName);
    }

    private void OnFavoritePromptApplied(object? sender, FavoritePromptAppliedEventArgs e)
    {
        ChatComposer.AppendFavoritePrompt(e.Prompt);
        CloseFavoritePrompts();
    }

    private void CloseFavoritePrompts()
    {
        FavoritePromptsPanel.Visibility = Visibility.Collapsed;
        ChatComposer.FocusInput();
    }

    private void OnTaskMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
