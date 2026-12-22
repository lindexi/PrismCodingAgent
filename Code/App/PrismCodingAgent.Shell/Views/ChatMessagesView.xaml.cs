using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

internal partial class ChatMessagesView : Grid
{
    private readonly ChatAutoScrollState _autoScrollState = new();
    private ChatViewModel? _scrollChat;

    /// <summary>初始化欢迎页和消息列表。</summary>
    public ChatMessagesView() => InitializeComponent();

    private void OnChatDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_scrollChat is not null)
        {
            _scrollChat.PropertyChanged -= OnChatPropertyChanged;
            _scrollChat.MessageSending -= OnMessageSending;
        }
        _scrollChat = e.NewValue as ChatViewModel;
        if (_scrollChat is not null)
        {
            _scrollChat.PropertyChanged += OnChatPropertyChanged;
            _scrollChat.MessageSending += OnMessageSending;
        }
        ResetScroll((ScrollViewer)sender);
    }

    private void OnMessageSending(object? sender, EventArgs e) => ResetScroll(MessagesScrollViewer);

    private void OnChatPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatViewModel.CurrentSessionId)) ResetScroll(MessagesScrollViewer);
    }

    private void ResetScroll(ScrollViewer viewer)
    {
        _autoScrollState.Reset();
        ScrollToEndAfterLayout(viewer);
    }

    private void OnPreviousMessage(object sender, RoutedEventArgs e) => JumpToMessage(false);

    private void OnNextMessage(object sender, RoutedEventArgs e) => JumpToMessage(true);

    private void JumpToMessage(bool forward)
    {
        const double tolerance = 4;
        var viewer = MessagesScrollViewer;
        double inset = viewer.ViewportHeight / 3;
        double anchor = viewer.VerticalOffset + inset;
        double offset = forward ? viewer.ScrollableHeight : 0;
        for (int i = 0; i < HistoryMessages.Items.Count; i++)
        {
            int index = forward ? i : HistoryMessages.Items.Count - 1 - i;
            if (HistoryMessages.ItemContainerGenerator.ContainerFromIndex(index) is not UIElement message) continue;
            double y = message.TranslatePoint(new Point(), HistoryMessages).Y;
            if (forward ? y > anchor + tolerance : y < anchor - tolerance)
            {
                offset = y - inset;
                break;
            }
        }
        viewer.ScrollToVerticalOffset(offset);
    }

    private void OnMessagesScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        if (!ReferenceEquals(e.OriginalSource, viewer)) return;
        if (_autoScrollState.HandleScrollChanged(viewer.VerticalOffset, viewer.ExtentHeight, viewer.ViewportHeight,
            e.ExtentHeightChange, e.ViewportHeightChange, e.VerticalChange))
            ScrollToEndAfterLayout(viewer);
    }

    private static void ScrollToEndAfterLayout(ScrollViewer viewer)
        => viewer.Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)viewer.ScrollToEnd);
}
