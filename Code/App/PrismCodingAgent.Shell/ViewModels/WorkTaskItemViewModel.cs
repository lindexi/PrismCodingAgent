using System;
using System.ComponentModel;
using System.Threading.Tasks;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>
/// 保存独立任务的界面上下文；切换导航不会销毁聊天对象。
/// </summary>
public sealed class WorkTaskItemViewModel : ViewModelBase
{
    private Guid? _pendingSessionId;
    private string _displayName;
    private bool _isActive;
    private bool _isEditing;
    private string _editedDisplayName = string.Empty;

    internal WorkTaskItemViewModel(WorkTaskRecord record, ChatViewModel chat, SessionListViewModel sessions)
    {
        Id = record.Id;
        _displayName = record.DisplayName;
        EditedWorkTaskAgent = record.WorkTaskAgent is null ? new WorkTaskAgent() : record.WorkTaskAgent with { };
        _pendingSessionId = record.LastSessionId;
        Chat = chat;
        Sessions = sessions;
        Runtime?.Controller.SetWorkTask(Id, DisplayName);
        ApplyWorkTaskAgent(record.WorkTaskAgent);
        Chat.PropertyChanged += OnChatChanged;
        Lang.LanguageChanged += OnLanguageChanged;
    }

    internal Guid LastSessionId => _pendingSessionId ?? Chat.CurrentSessionId;

    internal Task RestorePendingSessionAsync()
    {
        if (_pendingSessionId is not Guid id || Runtime is null) return Task.CompletedTask;

        _pendingSessionId = null;
        return Runtime.Controller.ResumeSessionAsync(id);
    }

    /// <summary>获取任务标识。</summary>
    public Guid Id { get; }
    /// <summary>获取独立于会话标题的任务名称。</summary>
    public string DisplayName
    {
        get => _displayName;
        internal set
        {
            if (!string.IsNullOrWhiteSpace(value) && SetField(ref _displayName, value.Trim()))
            {
                Runtime?.Controller.SetWorkTask(Id, _displayName);
            }
        }
    }
    /// <summary>获取待保存的智能体配置。</summary>
    public WorkTaskAgent EditedWorkTaskAgent { get; }
    /// <summary>获取任务聊天上下文。</summary>
    public ChatViewModel Chat { get; }
    /// <summary>获取任务历史导航上下文。</summary>
    public SessionListViewModel Sessions { get; }
    /// <summary>获取或设置导航选中状态。</summary>
    public bool IsActive { get => _isActive; internal set => SetField(ref _isActive, value); }
    /// <summary>获取或设置名称编辑状态。</summary>
    public bool IsEditing { get => _isEditing; set => SetField(ref _isEditing, value); }
    /// <summary>获取或设置待确认的任务名称。</summary>
    public string EditedDisplayName { get => _editedDisplayName; set => SetField(ref _editedDisplayName, value); }
    /// <summary>获取包含压缩阶段的任务活动状态。</summary>
    public bool IsWorking => Chat.IsRunning || Chat.IsCompressing || Chat.IsFinalizing || Chat.IsChangingWorkspace;
    /// <summary>获取任务当前状态文本。</summary>
    public string StatusText => IsWorking ? Lang.Current.WorkTask.Working : Lang.Current.WorkTask.Idle;
    internal CodingWorkTaskRuntime? Runtime => Chat.Runtime;

    internal void ApplyWorkTaskAgent(WorkTaskAgent? workTaskAgent)
        => Runtime?.Controller.WorkTaskAgent = workTaskAgent;

    internal void Detach()
    {
        Chat.PropertyChanged -= OnChatChanged;
        Lang.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
        => OnPropertyChanged(nameof(StatusText));

    private void OnChatChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsWorking));
        OnPropertyChanged(nameof(StatusText));
        if (e.PropertyName is nameof(ChatViewModel.NextRunWorkspacePath)
            or nameof(ChatViewModel.SelectedModel)
            or nameof(ChatViewModel.SelectedReasoningEffort))
        {
            OnPropertyChanged(e.PropertyName);
        }
    }
}
