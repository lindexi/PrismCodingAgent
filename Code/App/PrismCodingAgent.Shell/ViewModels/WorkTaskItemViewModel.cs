using System;
using System.Threading.Tasks;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>
/// 保存独立任务的界面上下文；切换导航不会销毁聊天对象。
/// </summary>
public sealed class WorkTaskItemViewModel : ViewModelBase
{
    private readonly CodingAgentWorkTask? _workTask;
    private string _displayName;
    private bool _isWorking;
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
        _isWorking = IsChatWorking;
        Sessions = sessions;
        Chat.ActivityChanged += OnActivityChanged;
        Lang.LanguageChanged += OnLanguageChanged;
    }

    internal WorkTaskItemViewModel(CodingAgentWorkTask task, AbilityCatalog? abilities)
        : this(task.Info, new ChatViewModel(task, abilities), new SessionListViewModel(task.RequireRuntime().Controller))
    {
        _workTask = task;
        task.InfoChanged += OnInfoChanged;
    }

    internal event EventHandler? Renamed;
    internal event EventHandler? CommandAvailabilityChanged;

    private void OnInfoChanged(object? sender, WorkTaskInfo info)
    {
        if (SetField(ref _displayName, info.DisplayName, nameof(DisplayName)))
            Renamed?.Invoke(this, EventArgs.Empty);
    }

    internal Task RestorePendingSessionAsync() => Runtime?.RestorePendingSessionAsync() ?? Task.CompletedTask;

    /// <summary>获取任务标识。</summary>
    public Guid Id { get; }
    /// <summary>获取独立于会话标题的任务名称。</summary>
    public string DisplayName => _displayName;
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
    public string EditedDisplayName
    {
        get => _editedDisplayName;
        set
        {
            bool wasEmpty = string.IsNullOrWhiteSpace(_editedDisplayName);
            if (SetField(ref _editedDisplayName, value) && wasEmpty != string.IsNullOrWhiteSpace(value))
                CommandAvailabilityChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    /// <summary>获取包含压缩阶段的任务活动状态。</summary>
    public bool IsWorking => _isWorking;
    private bool IsChatWorking => Chat.IsRunning || Chat.IsCompressing || Chat.IsFinalizing || Chat.IsChangingWorkspace;
    /// <summary>获取任务当前状态文本。</summary>
    public string StatusText => IsWorking ? Lang.Current.WorkTask.Working : Lang.Current.WorkTask.Idle;
    internal CodingWorkTaskRuntime? Runtime => Chat.Runtime;

    internal void Detach()
    {
        if (_workTask is not null) _workTask.InfoChanged -= OnInfoChanged;
        Chat.ActivityChanged -= OnActivityChanged;
        Lang.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
        => OnPropertyChanged(nameof(StatusText));

    private void OnActivityChanged(object? sender, EventArgs e)
    {
        if (!SetField(ref _isWorking, IsChatWorking, nameof(IsWorking))) return;
        OnPropertyChanged(nameof(StatusText));
        CommandAvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }
}
