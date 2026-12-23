using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>
/// 将一条 <see cref="CopilotChatMessage"/> 投影为聊天界面可绑定的消息项。
/// </summary>
public sealed class MessageItemViewModel : ChatEntryViewModel
{
    private readonly CopilotChatMessage _message;
    private bool _isDisposed;

    /// <summary>
    /// 使用指定消息创建显示投影。
    /// </summary>
    /// <param name="message">要投影的聊天消息。</param>
    public MessageItemViewModel(CopilotChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _message = message;
        CreateSessionFromSnapshotCommand = new SimpleCommand(
            () => CreateSessionFromSnapshotRequested?.Invoke(this, EventArgs.Empty),
            () => !_isDisposed && IsAssistantMessage);
        SpeakPlainlyCommand = new SimpleCommand(
            () => SpeakPlainlyRequested?.Invoke(this, EventArgs.Empty),
            () => !_isDisposed && IsAssistantMessage);
        _message.PropertyChanged += OnMessagePropertyChanged;
        Lang.Current.PropertyChanged += OnLanguageChanged;
    }

    /// <summary>
    /// 获取底层聊天消息。
    /// </summary>
    public CopilotChatMessage Message => _message;

    /// <summary>获取从此消息快照新建会话的命令。</summary>
    public System.Windows.Input.ICommand CreateSessionFromSnapshotCommand { get; }

    /// <summary>获取基于当前会话发起“说人话”的命令。</summary>
    public System.Windows.Input.ICommand SpeakPlainlyCommand { get; }

    /// <summary>请求基于当前会话发起“说人话”。</summary>
    public event EventHandler? SpeakPlainlyRequested;

    /// <summary>请求从此消息快照新建会话。</summary>
    public event EventHandler? CreateSessionFromSnapshotRequested;

    /// <summary>
    /// 获取作者显示名。
    /// </summary>
    public string Author => _message.Author;

    /// <summary>
    /// 获取公开正文。
    /// </summary>
    public override string Content => _message.Content;

    /// <summary>
    /// 获取包含思考、工具与子代理片段的完整内容。
    /// </summary>
    public string FullContent => _message.FullContent;

    /// <summary>
    /// 获取消息片段集合。
    /// </summary>
    public ObservableCollection<ICopilotChatMessageItem> MessageItems => _message.MessageItems;

    /// <summary>
    /// 获取消息时间文本。
    /// </summary>
    public string TimeText => _message.TimeText;

    /// <summary>
    /// 获取是否为用户消息。
    /// </summary>
    public bool IsUserMessage => _message.Role == ChatRole.User;

    /// <summary>
    /// 获取是否为 Copilot 消息。
    /// </summary>
    public bool IsAssistantMessage => _message.Role == ChatRole.Assistant;

    /// <summary>
    /// 获取是否为系统消息。
    /// </summary>
    public bool IsSystemMessage => _message.Role == ChatRole.System;

    /// <summary>
    /// 获取是否有 Token 用量详情。
    /// </summary>
    public bool HasUsageDetails => _message.HasUsageDetails;

    /// <summary>
    /// 获取 Token 用量摘要。
    /// </summary>
    public string UsageSummaryText
    {
        get
        {
            string totalUsageSummaryText = FormatTotalUsage(_message.TotalUsageDetails);
            if (_message.CurrentUsageDetails?.TotalTokenCount is not { } currentTotalTokenCount)
            {
                return totalUsageSummaryText;
            }

            string currentUsageSummaryText = Localizations.Lang.Format(Lang.Current.Chat.Usage.Current, currentTotalTokenCount);
            return string.IsNullOrWhiteSpace(totalUsageSummaryText)
                ? currentUsageSummaryText
                : $"{currentUsageSummaryText} {totalUsageSummaryText}";
        }
    }

    internal static string FormatTotalUsage(UsageDetails? usage)
    {
        if (usage is null)
        {
            return string.Empty;
        }

        var parts = new System.Collections.Generic.List<string>();
        if (usage.TotalTokenCount is { } total) parts.Add(Lang.Format(Lang.Current.Chat.Usage.Total, total));
        if (usage.InputTokenCount is { } input) parts.Add(Lang.Format(Lang.Current.Chat.Usage.Input, input));
        if (usage.OutputTokenCount is { } output) parts.Add(Lang.Format(Lang.Current.Chat.Usage.Output, output));
        if (usage.ReasoningTokenCount is { } reasoning) parts.Add(Lang.Format(Lang.Current.Chat.Usage.Reasoning, reasoning));
        if (usage.CachedInputTokenCount is { } cached) parts.Add(Lang.Format(Lang.Current.Chat.Usage.Cached, cached));
        return string.Join(" | ", parts);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _message.PropertyChanged -= OnMessagePropertyChanged;
        Lang.Current.PropertyChanged -= OnLanguageChanged;
        CreateSessionFromSnapshotRequested = null;
        SpeakPlainlyRequested = null;
        _isDisposed = true;
        ((SimpleCommand)CreateSessionFromSnapshotCommand).RaiseCanExecuteChanged();
        ((SimpleCommand)SpeakPlainlyCommand).RaiseCanExecuteChanged();
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(UsageSummaryText));

    private void OnMessagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CopilotChatMessage.Content):
                OnPropertyChanged(nameof(Content));
                break;
            case nameof(CopilotChatMessage.FullContent):
                OnPropertyChanged(nameof(FullContent));
                break;
            case nameof(CopilotChatMessage.HasUsageDetails):
                OnPropertyChanged(nameof(HasUsageDetails));
                break;
            case nameof(CopilotChatMessage.CurrentUsageDetails):
                OnPropertyChanged(nameof(UsageSummaryText));
                break;
            case nameof(CopilotChatMessage.UsageSummaryText):
                OnPropertyChanged(nameof(UsageSummaryText));
                break;
        }
    }
}
