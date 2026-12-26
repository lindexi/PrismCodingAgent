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
    private readonly CodingAgentWorkTask? _workTask;
    private readonly string _displayName;
    internal CodingAgentWorkTask WorkTask => _workTask ?? throw new InvalidOperationException("Design-time task has no runtime.");
    private bool _isActive;
    private bool _isEditing;
    private string _editedDisplayName = string.Empty;

    internal WorkTaskItemViewModel(WorkTaskInfo record, ChatViewModel chat, SessionListViewModel sessions)
    {
        Id = record.Id;
        _displayName = record.DisplayName;
        EditedWorkTaskAgent = record.WorkTaskAgent is null ? new WorkTaskAgentInfo() : record.WorkTaskAgent with { };
        Chat = chat;
        Sessions = sessions;
        Chat.PropertyChanged += OnChatChanged;
        Lang.LanguageChanged += OnLanguageChanged;
    }

    internal WorkTaskItemViewModel(CodingAgentWorkTask task, Abilities.AbilityCatalog? abilities)
        : this(task.Info, new ChatViewModel(task, abilities), new SessionListViewModel(task.RequireRuntime().Controller))
    {
        _workTask = task;
    }

    internal void RefreshName() => OnPropertyChanged(nameof(DisplayName));

    internal Task RestorePendingSessionAsync() => Runtime?.RestorePendingSessionAsync() ?? Task.CompletedTask;

    /// <summary>获取任务标识。</summary>
    public Guid Id { get; }
    /// <summary>获取独立于会话标题的任务名称。</summary>
    public string DisplayName => _workTask?.Info.DisplayName ?? _displayName;
    /// <summary>获取待保存的智能体配置。</summary>
    public WorkTaskAgentInfo EditedWorkTaskAgent { get; }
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
