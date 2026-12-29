using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using AgentLib.Model;
using DotNetCampus.Localizations;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Usage;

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
        Lang.LanguageChanged += OnLanguageChanged;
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
    public string UsageSummaryText => FormatUsageSummary(compact: true);

    /// <summary>获取精确的 Token 用量。</summary>
    public string UsageToolTip => FormatUsageSummary(compact: false);

    private string FormatUsageSummary(bool compact)
    {
        string total = FormatTotalUsage(_message.TotalUsageDetails, compact);
        if (_message.CurrentUsageDetails?.TotalTokenCount is not { } count)
        {
            return total;
        }

        string current = Lang.Format(Lang.Current.Chat.Usage.Current, FormatCount(count, compact));
        return string.IsNullOrWhiteSpace(total) ? current : $"{current} {total}";
    }

    private static string FormatCount(long count, bool compact) =>
        compact ? TokenAmounts.Compact(count) : count.ToString();

    internal static string FormatTotalUsage(UsageDetails? usage, bool compact)
    {
        if (usage is null)
        {
            return string.Empty;
        }

        var parts = new System.Collections.Generic.List<string>();
        var labels = Lang.Current.Chat.Usage;
        Add(labels.Total, usage.TotalTokenCount);
        Add(labels.Input, usage.InputTokenCount);
        Add(labels.Output, usage.OutputTokenCount);
        Add(labels.Reasoning, usage.ReasoningTokenCount);
        Add(labels.Cached, usage.CachedInputTokenCount);
        return string.Join(" | ", parts);

        void Add(LocalizedString<object> label, long? count)
        {
            if (count is { } value)
            {
                parts.Add(Lang.Format(label, FormatCount(value, compact)));
            }
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _message.PropertyChanged -= OnMessagePropertyChanged;
        Lang.LanguageChanged -= OnLanguageChanged;
        CreateSessionFromSnapshotRequested = null;
        SpeakPlainlyRequested = null;
        _isDisposed = true;
        ((SimpleCommand)CreateSessionFromSnapshotCommand).RaiseCanExecuteChanged();
        ((SimpleCommand)SpeakPlainlyCommand).RaiseCanExecuteChanged();
    }

    private void OnLanguageChanged() => NotifyUsageChanged();

    private void NotifyUsageChanged()
    {
        OnPropertyChanged(nameof(UsageSummaryText));
        OnPropertyChanged(nameof(UsageToolTip));
    }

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
            case nameof(CopilotChatMessage.UsageSummaryText):
                NotifyUsageChanged();
                break;
        }
    }
}
