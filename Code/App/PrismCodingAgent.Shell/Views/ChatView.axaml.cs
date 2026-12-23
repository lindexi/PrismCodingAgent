using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgentLib.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Shell;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.Views;

/// <summary>
/// 显示当前编程助手会话。
/// </summary>
public partial class ChatView : UserControl
{
    private static FilePickerFileType ImageFileType => new(Lang.Current.Chat.Image.Type)
    {
        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.gif", "*.webp", "*.bmp"],
        MimeTypes = ["image/png", "image/jpeg", "image/gif", "image/webp", "image/bmp"],
    };

    private readonly ChatAutoScrollState _autoScrollState = new();
    private ChatViewModel? _subscribedViewModel;
    /// <summary>收藏提示词文件的绑定属性。</summary>
    public static readonly StyledProperty<FileInfo?> PromptsFileProperty =
        AvaloniaProperty.Register<ChatView, FileInfo?>(nameof(PromptsFile));

    /// <summary>获取或设置应用级的收藏提示词文件。</summary>
    public FileInfo? PromptsFile
    {
        get => GetValue(PromptsFileProperty);
        set => SetValue(PromptsFileProperty, value);
    }

    /// <summary>
    /// 初始化聊天视图。
    /// </summary>
    public ChatView()
    {
        InitializeComponent();
        MessageInputTextBox.AddHandler(KeyDownEvent, MessageInputTextBox_OnKeyDown, RoutingStrategies.Tunnel);
        MessagesScrollViewer.ScrollChanged += OnMessagesScrollChanged;
        DataContextChanged += OnDataContextChanged;
        FavoritePromptsPanel.CloseRequested += (_, _) => CloseFavoritePrompts();
        FavoritePromptsPanel.PromptApplied += OnFavoritePromptApplied;
    }

    private async void OnOpenFavoritePrompts(object? sender, RoutedEventArgs e)
    {
        if (PromptsFile is not { } file || DataContext is not ChatViewModel chat) return;
        chat.IsChatSettingsOpen = false;
        await FavoritePromptsPanel.OpenAsync(file.FullName);
    }

    private void OnFavoritePromptApplied(object? sender, FavoritePromptAppliedEventArgs e)
    {
        if (DataContext is ChatViewModel chat)
        {
            chat.InputText += e.Prompt;
            int caret = chat.InputText.Length;
            MessageInputTextBox.SelectionStart = caret;
            MessageInputTextBox.SelectionEnd = caret;
            MessageInputTextBox.CaretIndex = caret;
        }
        CloseFavoritePrompts();
    }

    private void CloseFavoritePrompts()
    {
        FavoritePromptsPanel.IsVisible = false;
        MessageInputTextBox.Focus();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedViewModel.MessageSending -= OnMessageSending;
        }

        _subscribedViewModel = DataContext as ChatViewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged += OnViewModelPropertyChanged;
            _subscribedViewModel.MessageSending += OnMessageSending;
        }

        ResetAndScrollToEnd();
    }

    private void OnMessageSending(object? sender, EventArgs e) => ResetAndScrollToEnd();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatViewModel.CurrentSessionId))
        {
            ChatSettingsPanel.ChatUsage.Close();
            ResetAndScrollToEnd();
        }
    }

    private void OnPreviousMessage(object? sender, RoutedEventArgs e) => JumpToMessage(false);

    private void OnNextMessage(object? sender, RoutedEventArgs e) => JumpToMessage(true);

    private void OnPreviousSection(object? sender, RoutedEventArgs e) => JumpToMessage(false, includeSections: true);

    private void OnNextSection(object? sender, RoutedEventArgs e) => JumpToMessage(true, includeSections: true);

    private void JumpToMessage(bool forward, bool includeSections = false)
    {
        if (MessagesItemsControl.ItemsPanelRoot is not { } panel) return;
        var viewer = MessagesScrollViewer;
        const double tolerance = 4;
        double inset = viewer.Viewport.Height / 3;
        double anchor = viewer.Offset.Y + inset + (forward ? tolerance : -tolerance);
        var current = panel.Children.LastOrDefault(message => message.Bounds.Y < anchor);
        var target = forward ? panel.Children.FirstOrDefault(message => message.Bounds.Y > anchor) : current;
        double offset = target?.Bounds.Y - inset ?? (forward ? viewer.ScrollBarMaximum.Y : 0);

        if (includeSections && current?.GetVisualDescendants().OfType<ItemsControl>()
            .FirstOrDefault(control => control.Name == "MessagePartsList") is { ItemsPanelRoot: { } parts } list)
        {
            for (int i = 1; i < parts.Children.Count; i++)
            {
                if ((list.Items[i - 1] is CopilotChatTextItem) == (list.Items[i] is CopilotChatTextItem)) continue;
                if (parts.Children[i].TranslatePoint(default, panel) is not { } point) continue;
                if (forward ? point.Y <= anchor : point.Y >= anchor) continue;
                offset = point.Y - inset;
                if (forward) break;
            }
        }
        viewer.Offset = new Vector(viewer.Offset.X, offset);
    }

    private void OnMessagesScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        bool shouldScrollToEnd = _autoScrollState.HandleScrollChanged(
            MessagesScrollViewer.Offset.Y,
            MessagesScrollViewer.Extent.Height,
            MessagesScrollViewer.Viewport.Height,
            e.ExtentDelta.Y,
            e.ViewportDelta.Y,
            e.OffsetDelta.Y);

        if (shouldScrollToEnd)
        {
            ScrollToEndAfterLayout();
        }
    }

    private void ResetAndScrollToEnd()
    {
        _autoScrollState.Reset();
        ScrollToEndAfterLayout();
    }

    private void ScrollToEndAfterLayout()
    {
        Dispatcher.UIThread.Post(
            (Action)MessagesScrollViewer.ScrollToEnd,
            DispatcherPriority.Background);
    }

    private async void CopyContentMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { CommandParameter: MessageItemViewModel message })
        {
            try
            {
                await SetClipboardTextAsync(message.Content);
            }
            catch (Exception exception)
            {
                await ((DesktopApplication.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[ChatView][CopyContent]", "复制消息内容失败。", exception);
            }
        }
    }

    private async void CopyFullMessageMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { CommandParameter: MessageItemViewModel message })
        {
            try
            {
                await SetClipboardTextAsync(message.FullContent);
            }
            catch (Exception exception)
            {
                await ((DesktopApplication.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[ChatView][CopyFullMessage]", "复制完整消息失败。", exception);
            }
        }
    }

    private async void ImageButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { CommandParameter: CopilotChatImageItem imageItem })
        {
            return;
        }

        try
        {
            TemporaryImageViewer.Open(imageItem);
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or InvalidOperationException
                                          or System.ComponentModel.Win32Exception)
        {
            await ((DesktopApplication.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[ChatView][OpenImage]", "无法使用系统图片查看器打开聊天图片。", exception);
        }
    }

    private void ApproveToolButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: CopilotChatApprovalToolItem approvalToolItem }
            && DataContext is ChatViewModel viewModel)
        {
            viewModel.ApproveTool(approvalToolItem);
        }
    }

    private void RejectToolButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: CopilotChatApprovalToolItem approvalToolItem }
            && DataContext is ChatViewModel viewModel)
        {
            viewModel.RejectTool(approvalToolItem);
        }
    }

    private async void AddImageButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ChatViewModel viewModel
            || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storageProvider)
        {
            return;
        }

        CopilotChatSession? session = viewModel.NoticeSession;
        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Lang.Current.Chat.Image.PickerTitle,
                AllowMultiple = true,
                FileTypeFilter = [ImageFileType],
            });
        }
        catch (Exception exception)
        {
            await (session?.Logger).TryLogDiagnosticAsync("[ChatView][OpenImagePicker]", "打开图片选择器失败。", exception);
            await viewModel.AddSystemNoticeAsync(session, Localizations.Lang.Format(Lang.Current.Chat.Image.PickerFailed, exception.Message));
            return;
        }
        foreach (IStorageFile file in files)
        {
            await AddImageFileAsync(viewModel, session, file);
        }
    }

    private static async Task AddImageFileAsync(ChatViewModel viewModel, CopilotChatSession? session, IStorageFile file)
    {
        string? notice = null;
        var level = CopilotChatNoticeLevel.Error;
        try
        {
            await using Stream stream = await file.OpenReadAsync();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            byte[] data = buffer.ToArray();
            using var validationStream = new MemoryStream(data, writable: false);
            using var bitmap = new Bitmap(validationStream);
            if (!viewModel.TryAddImageAttachment(file.Name, data))
            {
                notice = Localizations.Lang.Format(Lang.Current.Chat.Image.Unsupported, file.Name);
                level = CopilotChatNoticeLevel.Warning;
            }
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or InvalidOperationException
                                          or ArgumentException)
        {
            notice = Localizations.Lang.Format(Lang.Current.Chat.Image.AttachFailed, file.Name, exception.Message);
        }

        if (notice is not null)
        {
            await viewModel.AddSystemNoticeAsync(session, notice, level);
        }
    }

    private void AbilitySelector_OnDropDownOpened(object? sender, EventArgs e)
    {
        if (DataContext is ChatViewModel viewModel)
        {
            viewModel.RefreshAbilities();
        }
    }

    private void RemoveImageButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: ImageAttachmentViewModel attachment }
            && DataContext is ChatViewModel viewModel)
        {
            viewModel.RemoveImageAttachment(attachment);
        }
    }

    private async void MessageInputTextBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            try
            {
                if (!await TryPasteClipboardImageAsync() && sender is TextBox textBox)
                {
                    textBox.Paste();
                }
            }
            catch (Exception exception)
            {
                await ((DesktopApplication.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[ChatView][Paste]", "粘贴剪贴板内容失败。", exception);
            }

            return;
        }

        if (e.Key != Key.Enter
            || !e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || DataContext is not ChatViewModel viewModel
            || !viewModel.SendCommand.CanExecute(null))
        {
            return;
        }

        e.Handled = true;
        viewModel.SendCommand.Execute(null);
    }

    private async Task<bool> TryPasteClipboardImageAsync()
    {
        if (DataContext is not ChatViewModel viewModel
            || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return false;
        }

        CopilotChatSession? session = viewModel.NoticeSession;
        IAsyncDataTransfer? dataTransfer = await clipboard.TryGetDataAsync();
        if (dataTransfer is null)
        {
            return false;
        }

        try
        {
            object? clipboardData = await dataTransfer.TryGetValueAsync(DataFormat.Bitmap);
            byte[]? imageData = await GetClipboardImageBytesAsync(clipboardData);
            if (imageData is not null)
            {
                using var validationStream = new MemoryStream(imageData, writable: false);
                using var bitmap = new Bitmap(validationStream);
                return viewModel.TryAddImageAttachment($"clipboard-{DateTime.Now:yyyyMMdd-HHmmss}.png", imageData);
            }

            bool handled = false;
            foreach (IStorageItem item in await dataTransfer.TryGetFilesAsync() ?? [])
            {
                if (item is IStorageFile file && ImageAttachmentViewModel.IsSupportedImageFileName(file.Name))
                {
                    handled = true;
                    await AddImageFileAsync(viewModel, session, file);
                }
            }

            return handled;
        }
        catch (Exception exception) when (exception is IOException
                                          or InvalidOperationException
                                          or ArgumentException)
        {
            await viewModel.AddSystemNoticeAsync(session, Localizations.Lang.Format(Lang.Current.Chat.Image.PasteFailed, exception.Message));
            return true;
        }
    }

    private static async Task<byte[]?> GetClipboardImageBytesAsync(object? clipboardData)
    {
        switch (clipboardData)
        {
            case byte[] bytes:
                return bytes;
            case MemoryStream memoryStream:
                return memoryStream.ToArray();
            case Stream stream:
                using (var buffer = new MemoryStream())
                {
                    await stream.CopyToAsync(buffer);
                    return buffer.ToArray();
                }
            case Bitmap bitmap:
                using (var buffer = new MemoryStream())
                {
#pragma warning disable CS0618
                    bitmap.Save(buffer);
#pragma warning restore CS0618
                    return buffer.ToArray();
                }
            default:
                return null;
        }
    }

    private async Task SetClipboardTextAsync(string text)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.Clipboard is null)
        {
            return;
        }

        var dataTransfer = new DataTransfer();
        dataTransfer.Add(DataTransferItem.CreateText(text));
        await topLevel.Clipboard.SetDataAsync(dataTransfer);
    }
}
