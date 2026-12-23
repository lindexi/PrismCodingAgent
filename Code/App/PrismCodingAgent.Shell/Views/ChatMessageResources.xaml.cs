using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgentLib.Model;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

internal partial class ChatMessageResources : ResourceDictionary
{
    /// <summary>加载消息模板及其交互处理程序。</summary>
    public ChatMessageResources() => InitializeComponent();

    internal static CommandBinding CreateCopyBinding()
        => new(ApplicationCommands.Copy, OnMessageCopyExecuted, OnMessageCopyCanExecute);

    private static void OnMessageCopyCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        if (e.Parameter is not string text) return;
        e.CanExecute = !string.IsNullOrEmpty(text);
        e.Handled = true;
    }

    private static void OnMessageCopyExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is not string text) return;
        Clipboard.SetText(text);
        e.Handled = true;
    }

    private void OnCopyMessageText(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { CommandParameter: string text }) Clipboard.SetText(text);
    }

    private void OnMessageImageClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: CopilotChatImageItem image } button)
        {
            ImageViewer.Open(button, image.Data, Lang.Current.Chat.Image.Type);
        }
    }

    private void OnApproveToolClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CopilotChatApprovalToolItem { CanRespondToApproval: true } item } element)
            FindApprovalChat(element)?.ApproveTool(item);
    }

    private void OnRejectToolClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CopilotChatApprovalToolItem { CanRespondToApproval: true } item } element)
            FindApprovalChat(element)?.RejectTool(item);
    }

    private static ChatViewModel? FindApprovalChat(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is FrameworkElement { DataContext: ChatViewModel chat }) return chat;
            if (current is FrameworkElement { DataContext: MainViewModel model }) return model.ActiveWorkTask?.Chat;
        }
        return null;
    }
}
