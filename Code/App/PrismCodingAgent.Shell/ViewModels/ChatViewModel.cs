using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Model;
using FileChange = AgentLib.Tools.WorkspaceFileChangeRecorder.FileChange;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Exceptions;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Workspace;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>
/// 表示右侧编程助手聊天区域。
/// </summary>
public sealed class ChatViewModel : ViewModelBase, IDisposable
{
    private readonly CopilotChatManager? _chatManager;
    private readonly CodingWorkTaskController? _workTaskController;
    private readonly CodingWorkspaceController? _workspaceController;
    private string _workspaceInput = string.Empty;
    private readonly AbilityCatalog? _abilityCatalog;
    internal CodingWorkTaskRuntime? Runtime { get; }
    private readonly WorkspaceChangedFilesProjection? _changedFiles;
    private readonly CodingAgentWorkTask? _task;
    private CodingAgentWorkTask? AttachedWorkTask => !_isDisposed && _task?.Runtime == Runtime ? _task : null;
    private CodingAgentWorkTask RequireAttachedWorkTask() => AttachedWorkTask ?? throw new InvalidOperationException("当前聊天已失效。");
    private CopilotChatSession? _subscribedSession;
    private LanguageModelOptionViewModel? _selectedModel;
    private AbilityOptionViewModel? _selectedAbility;
    private string _inputText = string.Empty;
    private bool _isAppendPending;
    private string _editedSessionTitle = string.Empty;
    private string? _runStatusText;
    private bool _isChatSettingsOpen;
    private SimpleCommand? _toggleChatSettingsCommand;
    private SimpleAsyncCommand? _updateSessionTitleCommand;

    /// <summary>获取或设置聊天设置是否显示。</summary>
    public bool IsChatSettingsOpen
    {
        get => _isChatSettingsOpen;
        set => SetField(ref _isChatSettingsOpen, value);
    }

    /// <summary>获取打开或关闭聊天设置的命令。</summary>
    public ICommand ToggleChatSettingsCommand => _toggleChatSettingsCommand ??=
        new SimpleCommand(() => IsChatSettingsOpen = !IsChatSettingsOpen);

    private bool _isDisposed;
    private SimpleAsyncCommand<CopilotChatNotice>? _retryChatCommand;

    private SimpleAsyncCommand<CopilotChatNotice> RetryChatCommand => _retryChatCommand ??= new
    (
        ContinueChatAsync,
        notice => AttachedWorkTask is not null && notice is not null && _workTaskController?.CanContinueChat(notice) == true
    );

    /// <summary>
    /// 创建用于占位和布局预览的聊天视图，禁用执行命令。
    /// </summary>
    public ChatViewModel()
    {
        RunOptions = new CodingChatRunOptions { EnableAutomaticCompression = false };
        SendCommand = new SimpleCommand(static () => { }, static () => false);
        CompressConversationCommand = new SimpleCommand(static () => { }, static () => false);
        StopCommand = new SimpleCommand(static () => { }, static () => false);
        StopLanguageServerCommand = new SimpleCommand(static () => { }, static () => false);
        ApplyWorkspaceCommand = new SimpleCommand(static () => { }, static () => false);
        PendingImages.CollectionChanged += OnPendingImagesCollectionChanged;
        InitializeReasoningEfforts();
        RebuildAbilities();
    }

    internal ChatViewModel(CodingAgentWorkTask task, AbilityCatalog? abilityCatalog = null)
    {
        _task = task;
        Runtime = task.RequireRuntime();
        RunOptions = Runtime.RunOptions;
        _chatManager = Runtime.ChatManager;
        _workTaskController = Runtime.Controller;
        _workspaceController = Runtime.WorkspaceController;
        _abilityCatalog = abilityCatalog;
        SendCommand = new SimpleAsyncCommand(SendAsync, () => CanSend, allowConcurrentExecutions: true, exceptionHandler: HandleChatCommandFailure);
        CompressConversationCommand = new SimpleAsyncCommand(CompressConversationAsync, () => CanCompressConversation);
        StopCommand = new SimpleAsyncCommand(_workTaskController.StopActiveRunByUserAsync, () => IsRunning, exceptionHandler: HandleChatCommandFailure);
        StopLanguageServerCommand = new SimpleAsyncCommand(StopLanguageServerAsync, () => CanStopLanguageServer);
        ApplyWorkspaceCommand = new SimpleAsyncCommand(ApplyWorkspaceAsync, () => CanApplyWorkspace);
        _chatManager.PropertyChanged += OnChatManagerPropertyChanged;
        _workTaskController.StateChanged += OnWorkTaskControllerStateChanged;
        _workspaceInput = _workspaceController.NextRunWorkspacePath ?? string.Empty;
        _workspaceController.WorkspaceApplied += OnWorkspaceApplied;
        _workspaceController.ChangingStateChanged += OnWorkspaceChangingStateChanged;
        if (_abilityCatalog is not null)
        {
            _abilityCatalog.Changed += OnAbilityCatalogChanged;
        }

        PendingImages.CollectionChanged += OnPendingImagesCollectionChanged;
        Runtime.ModelsChanged += OnModelsChanged;
        OnModelsChanged(Runtime);
        InitializeReasoningEfforts();
        RebuildAbilities();
        AttachSession(_chatManager.SelectedSession);
        _changedFiles = new WorkspaceChangedFilesProjection(Runtime.CodingAgent.FileChangeRecorder);
        ClearWorkspaceChangesCommand = new SimpleCommand(_changedFiles.Reset);
    }

    /// <summary>获取按最近写入顺序排列的文件变更。</summary>
    public ReadOnlyObservableCollection<FileChange>? ChangedFiles => _changedFiles?.Changes;

    /// <summary>清空当前工作任务的文件变更记录。</summary>
    public ICommand? ClearWorkspaceChangesCommand { get; }

    /// <summary>
    /// 获取是否仅有预设欢迎信息，尚无实际对话。
    /// </summary>
    public bool ShowWelcome => Messages.All(item => item is MessageItemViewModel { Message.IsPresetInfo: true });

    /// <summary>获取当前会话标题。</summary>
    public string CurrentSessionTitle => _subscribedSession?.Title ?? Lang.Current.Chat.Title;

    /// <summary>获取或设置待更新的当前会话标题。</summary>
    public string EditedSessionTitle
    {
        get => _editedSessionTitle;
        set
        {
            if (SetField(ref _editedSessionTitle, value))
            {
                _updateSessionTitleCommand?.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>获取更新当前会话标题的命令。</summary>
    public ICommand UpdateSessionTitleCommand => _updateSessionTitleCommand ??= new SimpleAsyncCommand
    (
        UpdateSessionTitleAsync, CanUpdateSessionTitle
    );

    /// <summary>
    /// 获取当前会话 ID。
    /// </summary>
    public Guid CurrentSessionId => _subscribedSession?.SessionId ?? Guid.Empty;

    /// <summary>
    /// 获取当前状态说明。
    /// </summary>
    public string StatusText => _runStatusText ?? (SelectedModel is { } model
        ? Localizations.Lang.Format(Lang.Current.Chat.Model.Current, model.DisplayName)
        : _chatManager is not null
            ? Lang.Current.Chat.Model.Empty
            : Lang.Current.App.Initializing);

    /// <summary>
    /// 获取当前进程可用的语言模型。
    /// </summary>
    public IReadOnlyList<LanguageModelOptionViewModel> AvailableModels { get; private set; } = [];

    /// <summary>
    /// 获取可选择的思考强度。
    /// </summary>
    public ObservableCollection<ReasoningEffortOptionViewModel> AvailableReasoningEfforts { get; } = new(ReasoningEffortOptionViewModel.CreateOptions());

    /// <summary>
    /// 获取或设置当前思考强度。
    /// </summary>
    public ReasoningEffortOptionViewModel? SelectedReasoningEffort
    {
        get => AvailableReasoningEfforts.FirstOrDefault(option => option.Value == RunOptions.ReasoningEffort);
        set
        {
            if (_isDisposed || value is null || !AvailableReasoningEfforts.Contains(value)) return;
            if (_task is null)
            {
                RunOptions.ReasoningEffort = value.Value;
                return;
            }
            if (AttachedWorkTask is { } task && value.Value != RunOptions.ReasoningEffort)
                _ = ObserveSelectionAsync(task.SetReasoningEffortAsync(value.Value));
        }
    }

    /// <summary>
    /// 获取或设置当前对话使用的语言模型。
    /// </summary>
    public LanguageModelOptionViewModel? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (AttachedWorkTask is not { } task || value is null || value == _selectedModel || !AvailableModels.Contains(value)) return;
            _ = ObserveSelectionAsync(task.SelectModelAsync(value.DisplayName));
        }
    }

    /// <summary>
    /// 获取发送按钮文本。
    /// </summary>
    public string SendButtonText => IsRunning ? Lang.Current.Chat.Input.Interrupt : Lang.Current.Chat.Input.Send;

    /// <summary>获取或设置是否在当前运行成功后发送草稿。</summary>
    public bool IsAppendPending
    {
        get => _isAppendPending;
        set
        {
            if (SetField(ref _isAppendPending, value && IsRunning))
            {
                OnPropertyChanged(nameof(AppendButtonText));
            }
        }
    }

    /// <summary>获取追加按钮文本。</summary>
    public string AppendButtonText => IsAppendPending ? Lang.Current.Chat.Input.AppendPending : Lang.Current.Chat.Input.Append;

    /// <summary>获取可选择的发送前能力。</summary>
    public ObservableCollection<AbilityOptionViewModel> AvailableAbilities { get; } = [];

    /// <summary>获取或设置当前发送前能力。</summary>
    public AbilityOptionViewModel? SelectedAbility
    {
        get => _selectedAbility;
        set
        {
            if (value is not null && AvailableAbilities.Contains(value) && SetField(ref _selectedAbility, value))
            {
                OnPropertyChanged(nameof(SendButtonText));
                OnPropertyChanged(nameof(CanSend));
                RaiseCommandCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// 获取消息投影集合。
    /// </summary>
    public ObservableCollection<ChatEntryViewModel> Messages { get; } = [];

    /// <summary>
    /// 获取待随下一条消息发送的图片附件。
    /// </summary>
    public ObservableCollection<ImageAttachmentViewModel> PendingImages { get; } = [];

    /// <summary>
    /// 获取或设置输入文本。
    /// </summary>
    public string InputText
    {
        get => _inputText;
        set
        {
            if (SetField(ref _inputText, value))
            {
                OnPropertyChanged(nameof(CanSend));
                RaiseCommandCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// 获取或设置下一次发送是否启用循环迭代。
    /// </summary>
    public CodingLoopOptions LoopOptions { get; } = new();

    /// <summary>获取界面与执行共享的运行设置。</summary>
    public CodingChatRunOptions RunOptions { get; }

    /// <summary>
    /// 获取或设置下一次新运行是否选择 Responses API。
    /// </summary>
    public bool IsResponsesApiEnabled
    {
        get => Runtime?.IsResponsesApiEnabled ?? field;
        set
        {
            if (_isDisposed || IsResponsesApiEnabled == value) return;
            if (Runtime is not null) Runtime.IsResponsesApiEnabled = value;
            else field = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 获取发送命令。
    /// </summary>
    public ICommand SendCommand { get; }

    /// <summary>有效消息准备完成、即将提交发送时发生。</summary>
    public event EventHandler? MessageSending;
    internal event EventHandler? SessionChanged;
    internal event EventHandler? ActivityChanged;
    internal event EventHandler? WorkspaceChanged;

    /// <summary>
    /// 获取压缩当前对话命令。
    /// </summary>
    public ICommand CompressConversationCommand { get; }

    /// <summary>
    /// 获取停止命令。
    /// </summary>
    public ICommand StopCommand { get; }

    /// <summary>
    /// 获取停止 Roslyn Language Server 的命令。
    /// </summary>
    public ICommand StopLanguageServerCommand { get; }

    /// <summary>
    /// 获取应用工作路径命令。
    /// </summary>
    public ICommand ApplyWorkspaceCommand { get; }

    /// <summary>
    /// 获取是否可发送消息。
    /// </summary>
    public bool CanSend
    {
        get
        {
            if (AttachedWorkTask is null) return false;
            if (SelectedAbility?.IsCompression == true)
            {
                return _workTaskController?.CanCompressConversation == true && PendingImages.Count == 0;
            }

            return _workTaskController?.CanSend == true
                   && (LoopOptions.IsEnabled
                       ? !string.IsNullOrWhiteSpace(InputText)
                       : !string.IsNullOrWhiteSpace(InputText) || PendingImages.Count > 0);
        }
    }

    /// <summary>
    /// 获取当前对话是否可以压缩。
    /// </summary>
    public bool CanCompressConversation => AttachedWorkTask is not null && _workTaskController?.CanCompressConversation == true;

    /// <summary>
    /// 获取当前是否可以停止 Roslyn Language Server。
    /// </summary>
    public bool CanStopLanguageServer => AttachedWorkTask is not null && !IsRunning && !IsCompressing;

    /// <summary>
    /// 获取是否存在待发送图片。
    /// </summary>
    public bool HasPendingImages => PendingImages.Count > 0;

    /// <summary>
    /// 获取是否正在运行。
    /// </summary>
    public bool IsRunning => _workTaskController?.IsRunActive == true || _workTaskController?.IsLoopActive == true;

    /// <summary>
    /// 获取当前是否正在压缩对话。
    /// </summary>
    public bool IsCompressing => _workTaskController?.IsCompressionActive == true;

    /// <summary>获取当前是否正在完成最终保存。</summary>
    public bool IsFinalizing => _workTaskController?.IsFinalizing == true;

    /// <summary>
    /// 获取或设置待应用的工作路径。
    /// </summary>
    public string WorkspaceInput
    {
        get => _workspaceInput;
        set => SetField(ref _workspaceInput, value ?? string.Empty);
    }

    /// <summary>
    /// 获取当前已提交的工作路径。
    /// </summary>
    public string? NextRunWorkspacePath => _workspaceController?.NextRunWorkspacePath;

    /// <summary>
    /// 获取工作路径状态文本。
    /// </summary>
    public string WorkspaceStatusText => _workspaceController?.StatusText ?? Lang.Current.Workspace.Uninitialized;

    /// <summary>
    /// 获取是否正在切换工作路径。
    /// </summary>
    public bool IsChangingWorkspace => _workspaceController?.IsChangingWorkspace == true;

    /// <summary>
    /// 获取当前是否可以应用工作路径。
    /// </summary>
    public bool CanApplyWorkspace => AttachedWorkTask is not null && !IsChangingWorkspace;

    internal event EventHandler<Exception>? SelectionFailed;

    private async Task ObserveSelectionAsync(Task selection)
    {
        try { await selection; }
        catch (Exception error)
        {
            (_task?.Application.ProcessLogger).LogDiagnostic("[ChatViewModel][Selection]",
                $"WorkTaskId={_task?.Id}", error);
            SelectionFailed?.Invoke(this, error);
        }
    }

    private void InitializeReasoningEfforts()
    {
        RunOptions.PropertyChanged += OnRunOptionsChanged;
        Lang.LanguageChanged += OnLanguageChanged;
    }

    private void OnModelsChanged(CodingWorkTaskRuntime runtime)
    {
        var models = runtime.EndpointManager.GetSupportedModels();
        bool changed = !AvailableModels.Select(option => option.Model).SequenceEqual(models);
        if (changed) AvailableModels = models.Select(model => new LanguageModelOptionViewModel(model)).ToArray();
        var selected = AvailableModels.FirstOrDefault(option => ReferenceEquals(option.Model, runtime.EndpointManager.PrimaryModel));
        bool selectionChanged = _selectedModel != selected;
        _selectedModel = selected;
        if (changed) OnPropertyChanged(nameof(AvailableModels));
        if (!selectionChanged) return;
        OnPropertyChanged(nameof(SelectedModel));
        OnPropertyChanged(nameof(StatusText));
    }

    private void OnRunOptionsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodingChatRunOptions.ReasoningEffort)) OnPropertyChanged(nameof(SelectedReasoningEffort));
    }

    /// <summary>
    /// 尝试添加一张待发送图片。
    /// </summary>
    /// <param name="fileName">图片文件名。</param>
    /// <param name="data">图片二进制数据。</param>
    /// <returns>图片格式受支持且数据非空时返回 <see langword="true"/>。</returns>
    public bool TryAddImageAttachment(string fileName, ReadOnlyMemory<byte> data)
    {
        if (!ImageAttachmentViewModel.TryCreate(fileName, data, out ImageAttachmentViewModel? attachment))
        {
            return false;
        }

        PendingImages.Add(attachment);
        return true;
    }

    /// <summary>
    /// 移除一张待发送图片。
    /// </summary>
    /// <param name="attachment">要移除的图片附件。</param>
    public void RemoveImageAttachment(ImageAttachmentViewModel attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        PendingImages.Remove(attachment);
    }

    internal CopilotChatSession? NoticeSession => _subscribedSession;

    internal Task AddSystemNoticeAsync
    (
        CopilotChatSession? session, string content,
        CopilotChatNoticeLevel level = CopilotChatNoticeLevel.Error
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);
        return AddSystemMessageAsync(session, content, level);
    }

    /// <summary>
    /// 同意指定审批工具继续执行。
    /// </summary>
    /// <param name="approvalToolItem">等待审批的工具片段。</param>
    public void ApproveTool(CopilotChatApprovalToolItem approvalToolItem)
    {
        ArgumentNullException.ThrowIfNull(approvalToolItem);
        _chatManager?.ApproveToolExecution(approvalToolItem);
    }

    /// <summary>
    /// 拒绝指定审批工具继续执行。
    /// </summary>
    /// <param name="approvalToolItem">等待审批的工具片段。</param>
    public void RejectTool(CopilotChatApprovalToolItem approvalToolItem)
    {
        ArgumentNullException.ThrowIfNull(approvalToolItem);
        _chatManager?.RejectToolExecution(approvalToolItem);
    }

    private void OnWorkspaceApplied(object? sender, WorkspaceChangeResult result)
    {
        WorkspaceInput = result.CurrentPath ?? string.Empty;
        if (result.PreviousPath == result.CurrentPath) return;
        OnPropertyChanged(nameof(NextRunWorkspacePath));
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnWorkspaceChangingStateChanged(object? sender, EventArgs e)
    {
        if (!IsChangingWorkspace) OnPropertyChanged(nameof(WorkspaceStatusText));
        OnPropertyChanged(nameof(IsChangingWorkspace));
        OnPropertyChanged(nameof(CanApplyWorkspace));
        ActivityChanged?.Invoke(this, EventArgs.Empty);
        RaiseCommandCanExecuteChanged();
    }

    private async Task ApplyWorkspaceAsync()
    {
        if (_workspaceController is null || !CanApplyWorkspace)
        {
            return;
        }

        CopilotChatSession? session = _subscribedSession;
        try
        {
            await ChangeWorkspaceAsync(WorkspaceInput).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            string message = Lang.Current.Workspace.Cancelled;
            (session?.Logger).LogDiagnostic("[ChatViewModel][ChangeWorkspace]", message);
            await AddSystemMessageAsync(session, message).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            (session?.Logger).LogDiagnostic("[ChatViewModel][ChangeWorkspace]", "工作路径切换失败。", exception);
            await AddSystemMessageAsync
                (session, Localizations.Lang.Format(Lang.Current.Workspace.Failed, exception.Message)).ConfigureAwait
                (true);
        }
    }

    internal Task<WorkspaceChangeResult> ChangeWorkspaceAsync(string? path, CancellationToken cancellationToken = default)
    {
        if (!CanApplyWorkspace)
        {
            throw new InvalidOperationException("当前无法应用工作路径。");
        }

        return RequireAttachedWorkTask().ChangeWorkspaceAsync(path, cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        if (_chatManager is not null)
        {
            _chatManager.PropertyChanged -= OnChatManagerPropertyChanged;
        }

        if (_workTaskController is not null)
        {
            _workTaskController.StateChanged -= OnWorkTaskControllerStateChanged;
        }

        if (_workspaceController is not null)
        {
            _workspaceController.WorkspaceApplied -= OnWorkspaceApplied;
            _workspaceController.ChangingStateChanged -= OnWorkspaceChangingStateChanged;
        }

        if (_abilityCatalog is not null)
        {
            _abilityCatalog.Changed -= OnAbilityCatalogChanged;
        }

        if (Runtime is not null)
        {
            Runtime.ModelsChanged -= OnModelsChanged;
        }
        RunOptions.PropertyChanged -= OnRunOptionsChanged;
        _changedFiles?.Dispose();
        Lang.LanguageChanged -= OnLanguageChanged;
        DetachSession();
        ClearMessages();
        PendingImages.CollectionChanged -= OnPendingImagesCollectionChanged;
        PendingImages.Clear();
    }

    private void OnWorkTaskControllerStateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanSend));
        OnPropertyChanged(nameof(CanCompressConversation));
        OnPropertyChanged(nameof(CanStopLanguageServer));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsCompressing));
        OnPropertyChanged(nameof(IsFinalizing));
        ActivityChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(SendButtonText));
        RaiseCommandCanExecuteChanged();
        foreach (NoticeItemViewModel notice in Messages.OfType<NoticeItemViewModel>())
        {
            notice.UpdateContinuation(_workTaskController?.HasChatContinuation(notice.Notice) == true);
        }

        _retryChatCommand?.RaiseCanExecuteChanged();
    }

    private async Task StopLanguageServerAsync()
    {
        if (_workTaskController is null || !CanStopLanguageServer)
        {
            return;
        }

        CopilotChatSession? session = _subscribedSession;
        CopilotChatNoticeLevel level = CopilotChatNoticeLevel.Information;
        try
        {
            bool stopped = await _workTaskController.StopLanguageServerAsync().ConfigureAwait(true);
            _runStatusText = stopped
                ? Lang.Current.LanguageServer.Stopped
                : Lang.Current.LanguageServer.NotRunning;
        }
        catch (Exception exception)
        {
            level = CopilotChatNoticeLevel.Error;
            _runStatusText = Localizations.Lang.Format(Lang.Current.LanguageServer.StopFailed, exception.Message);
        }
        finally
        {
            OnPropertyChanged(nameof(StatusText));
        }

        await AddSystemMessageAsync(session, StatusText, level).ConfigureAwait(true);
    }

    private Task CompressConversationAsync() => CompressConversationAsync(null);

    private async Task CompressConversationAsync(string? compressionRequest)
    {
        if (!CanCompressConversation) return;

        _runStatusText = Lang.Current.Chat.Compression.InProgress;
        OnPropertyChanged(nameof(StatusText));
        try
        {
            if (!await RequireAttachedWorkTask().CompressAsync(compressionRequest))
            {
                _runStatusText = Lang.Current.Chat.Compression.Unavailable;
                return;
            }

            _runStatusText = Lang.Current.Chat.Compression.Completed;
        }
        catch (OperationCanceledException)
        {
            _runStatusText = Lang.Current.Chat.Compression.Cancelled;
        }
        catch (Exception exception)
        {
            _runStatusText = exception is SessionSaveException ? Lang.Current.Failure.SessionSave
                : Lang.Format(Lang.Current.Chat.Compression.Failed, exception.Message);
        }
        finally
        {
            OnPropertyChanged(nameof(StatusText));
        }
    }

    private static string FormatRunFailure(Exception error) => error is SessionSaveException
        ? Lang.Current.Failure.SessionSave : Lang.Format(Lang.Current.Chat.RunFailed, error.Message);

    private void HandleChatCommandFailure(Exception error)
    {
        _runStatusText = Lang.Format(Lang.Current.Common.OperationFailed, error.Message);
        OnPropertyChanged(nameof(StatusText));
        (_subscribedSession?.Logger).LogDiagnostic("[ChatViewModel][Command]",
            $"WorkTaskId={_task?.Id}; SessionId={CurrentSessionId}", error);
    }

    private async Task SendAsync()
    {
        if (_workTaskController is null || !CanSend || SelectedAbility is null)
        {
            return;
        }

        AbilityOptionViewModel ability = SelectedAbility;
        string originalInput = InputText;
        if (ability.IsCompression)
        {
            string compressionRequest = ability.Definition.Expand(originalInput);
            InputText = string.Empty;
            SelectProgrammingAbility();
            await CompressConversationAsync(compressionRequest).ConfigureAwait(true);
            return;
        }

        string expandedInput = ability.Definition.Expand(originalInput);
        var contents = new List<AIContent>(PendingImages.Count + 1);
        if (!string.IsNullOrWhiteSpace(expandedInput))
        {
            contents.Add(new TextContent(expandedInput));
        }

        foreach (ImageAttachmentViewModel attachment in PendingImages)
        {
            contents.Add(new DataContent(attachment.Data.ToMemory(), attachment.MimeType));
        }

        bool isInterruption = IsRunning;
        bool runLoopIteration = LoopOptions.IsEnabled && !isInterruption;

        InputText = string.Empty;
        PendingImages.Clear();
        SelectProgrammingAbility();
        _runStatusText = isInterruption ? Lang.Current.Chat.Input.InterruptSubmitting : Lang.Current.Chat.Running;
        OnPropertyChanged(nameof(StatusText));
        try
        {
            MessageSending?.Invoke(this, EventArgs.Empty);
            if (runLoopIteration)
            {
                await RequireAttachedWorkTask().RunLoopAsync(expandedInput, LoopOptions);
            }
            else
            {
                var session = await RequireAttachedWorkTask().SubmitAsync(contents, CancellationToken.None);
                if (session is not null && AttachedWorkTask is not null
                    && Runtime?.SettingsService.AppliedShellSettings.IsAutomaticSessionTitleEnabled == true)
                {
                    _ = _workTaskController.TryGenerateSessionTitleAsync(session);
                }
            }

            _runStatusText = isInterruption && IsRunning
                ? Lang.Current.Chat.Input.InterruptSubmitted
                : IsRunning
                    ? Lang.Current.Chat.Running
                    : null;
        }
        catch (OperationCanceledException)
        {
            if (!isInterruption) IsAppendPending = false;
            _runStatusText = Lang.Current.Chat.Stopped;
            return;
        }
        catch (Exception exception)
        {
            if (!isInterruption) IsAppendPending = false;
            _runStatusText = FormatRunFailure(exception);
            return;
        }
        finally
        {
            OnPropertyChanged(nameof(StatusText));
        }

        if (!isInterruption)
        {
            await SendPendingAppendAsync().ConfigureAwait(true);
        }
    }

    internal Task SendMessageAsync(IReadOnlyList<AIContent> contents, CancellationToken cancellationToken = default) =>
        RequireAttachedWorkTask().SubmitAsync(contents, cancellationToken);

    private Task SendPendingAppendAsync()
    {
        if (!IsAppendPending) return Task.CompletedTask;
        IsAppendPending = false;
        if (_isDisposed || string.IsNullOrWhiteSpace(InputText))
        {
            return Task.CompletedTask;
        }

        return SendAsync();
    }

    /// <summary>在能力菜单打开时异步刷新目录，不阻塞菜单展示。</summary>
    public void RefreshAbilities()
    {
        if (_abilityCatalog is not null)
        {
            _ = _abilityCatalog.RefreshAsync();
        }
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(SendButtonText));
        OnPropertyChanged(nameof(AppendButtonText));
        OnPropertyChanged(nameof(CurrentSessionTitle));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(WorkspaceStatusText));
        foreach (ReasoningEffortOptionViewModel option in AvailableReasoningEfforts)
        {
            option.RefreshDisplayName();
        }

        foreach (AbilityOptionViewModel option in AvailableAbilities)
        {
            option.RefreshDisplayName();
        }
    }

    private void OnAbilityCatalogChanged(object? sender, EventArgs e)
    {
        if (UiThreadDispatcher.CheckAccess()) RefreshMenu();
        else UiThreadDispatcher.Post(RefreshMenu);

        void RefreshMenu()
        {
            if (_isDisposed) return;
            try { RebuildAbilities(); }
            catch (Exception error) { HandleChatCommandFailure(error); }
        }
    }

    private void RebuildAbilities()
    {
        string selectedId = SelectedAbility?.Id ?? AbilityCatalog.ProgrammingId;
        AvailableAbilities.Clear();
        AvailableAbilities.Add
        (
            new AbilityOptionViewModel
            (
                new AbilityDefinition
                (
                    AbilityCatalog.ProgrammingId, Lang.Current.Chat.Input.Programming, null, null
                )
            )
        );
        AbilityCollection abilities = _abilityCatalog?.Current ?? AbilityCollection.Empty;
        AvailableAbilities.Add
        (
            new AbilityOptionViewModel
            (
                new AbilityDefinition
                (
                    AbilityCatalog.CompressionId,
                    abilities.CompressionDisplayName ?? Lang.Current.Chat.Input.CompressWithInstructions,
                    abilities.CompressionPrompt,
                    null
                ), usesDefaultCompressionName: abilities.CompressionDisplayName is null
            )
        );
        foreach (AbilityDefinition ability in abilities.Items)
        {
            AvailableAbilities.Add(new AbilityOptionViewModel(ability));
        }

        _selectedAbility = AvailableAbilities.FirstOrDefault
                           (item =>
                               string.Equals(item.Id, selectedId, StringComparison.OrdinalIgnoreCase)
                           )
                           ?? AvailableAbilities[0];
        OnPropertyChanged(nameof(SelectedAbility));
        OnPropertyChanged(nameof(SendButtonText));
        OnPropertyChanged(nameof(CanSend));
        RaiseCommandCanExecuteChanged();
    }

    private void SelectProgrammingAbility()
    {
        SelectedAbility = AvailableAbilities.First(item => item.Id == AbilityCatalog.ProgrammingId);
    }

    private void OnPendingImagesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasPendingImages));
        OnPropertyChanged(nameof(CanSend));
        RaiseCommandCanExecuteChanged();
    }

    private void RaiseCommandCanExecuteChanged()
    {
        if (SendCommand is SimpleAsyncCommand sendCommand)
        {
            sendCommand.RaiseCanExecuteChanged();
        }

        if (CompressConversationCommand is SimpleAsyncCommand compressConversationCommand)
        {
            compressConversationCommand.RaiseCanExecuteChanged();
        }

        if (StopCommand is SimpleAsyncCommand stopCommand)
        {
            stopCommand.RaiseCanExecuteChanged();
        }

        if (ApplyWorkspaceCommand is SimpleAsyncCommand applyWorkspaceCommand)
        {
            applyWorkspaceCommand.RaiseCanExecuteChanged();
        }

        if (StopLanguageServerCommand is SimpleAsyncCommand stopLanguageServerCommand)
        {
            stopLanguageServerCommand.RaiseCanExecuteChanged();
        }

        _updateSessionTitleCommand?.RaiseCanExecuteChanged();
    }

    /// <summary>获取生成并更新当前会话标题的命令。</summary>
    public ICommand GenerateSessionTitleCommand => _generateSessionTitleCommand ??= new SimpleAsyncCommand
    (
        GenerateSessionTitleAsync,
        () => _chatManager is not null && _subscribedSession is not null && _workTaskController is not null,
        exceptionHandler: exception =>
        {
            (_subscribedSession?.Logger).LogDiagnostic("[ChatViewModel][GenerateSessionTitle]", "生成会话标题失败。", exception);
            _runStatusText = Localizations.Lang.Format(Lang.Current.Session.TitleGenerationFailed, exception.Message);
            OnPropertyChanged(nameof(StatusText));
        }
    );

    private SimpleAsyncCommand? _generateSessionTitleCommand;

    private async Task GenerateSessionTitleAsync()
    {
        if (_subscribedSession is not { } session || _chatManager is null || _workTaskController is null)
        {
            return;
        }

        var generator = new SessionTitleGenerator(_chatManager.AgentApiEndpointManager);
        string? title = await generator.GenerateTitlePreviewAsync(session).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(title))
        {
            await _workTaskController.RenameSessionAsync(session, title).ConfigureAwait(true);
            await AddSystemMessageAsync(session,
                Localizations.Lang.Format(Lang.Current.Session.TitleUpdated, session.Title)).ConfigureAwait(true);
        }
    }

    private bool CanUpdateSessionTitle()
        => AttachedWorkTask is not null
           && !string.IsNullOrWhiteSpace(EditedSessionTitle)
           && !string.Equals(EditedSessionTitle.Trim(), CurrentSessionTitle, StringComparison.Ordinal);

    private async Task UpdateSessionTitleAsync()
    {
        if (_workTaskController is null)
        {
            return;
        }

        var session = _subscribedSession;
        if (session is null) return;
        try { await _workTaskController.RenameSessionAsync(session, EditedSessionTitle); }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[ChatViewModel][RenameSession]",
                $"WorkTaskId={_task?.Id}; SessionId={session.SessionId}", error);
            if (session != _subscribedSession) return;
            _runStatusText = Lang.Current.History.OperationFailed;
            OnPropertyChanged(nameof(StatusText));
        }
    }

    private void OnChatManagerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CopilotChatManager.SelectedSession) && _chatManager is not null)
        {
            AttachSession(_chatManager.SelectedSession);
            OnPropertyChanged(nameof(CanCompressConversation));
            RaiseCommandCanExecuteChanged();
        }
    }

    private void AttachSession(CopilotChatSession session)
    {
        if (ReferenceEquals(_subscribedSession, session))
        {
            return;
        }

        DetachSession();
        ClearMessages();
        _subscribedSession = session;
        _subscribedSession.PropertyChanged += OnSessionPropertyChanged;
        _subscribedSession.Entries.CollectionChanged += OnChatMessagesCollectionChanged;
        foreach (CopilotChatEntry entry in _subscribedSession.Entries)
        {
            Messages.Add(CreateEntryViewModel(entry));
        }

        OnPropertyChanged(nameof(ShowWelcome));
        OnPropertyChanged(nameof(CurrentSessionId));
        OnPropertyChanged(nameof(CurrentSessionTitle));
        EditedSessionTitle = CurrentSessionTitle;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void DetachSession()
    {
        if (_subscribedSession is null)
        {
            return;
        }

        _subscribedSession.PropertyChanged -= OnSessionPropertyChanged;
        _subscribedSession.Entries.CollectionChanged -= OnChatMessagesCollectionChanged;
        _subscribedSession = null;
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CopilotChatSession.Title))
        {
            OnPropertyChanged(nameof(CurrentSessionTitle));
            EditedSessionTitle = CurrentSessionTitle;
        }
    }

    private void OnChatMessagesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
        {
            foreach (CopilotChatEntry entry in e.NewItems)
            {
                Messages.Add(CreateEntryViewModel(entry));
            }

            OnPropertyChanged(nameof(ShowWelcome));
            return;
        }

        RebuildMessages();
        OnPropertyChanged(nameof(ShowWelcome));
    }

    private void RebuildMessages()
    {
        ClearMessages();
        if (_subscribedSession is null)
        {
            return;
        }

        foreach (CopilotChatEntry entry in _subscribedSession.Entries)
        {
            Messages.Add(CreateEntryViewModel(entry));
        }
    }

    private void ClearMessages()
    {
        foreach (ChatEntryViewModel message in Messages)
        {
            message.Dispose();
        }

        Messages.Clear();
    }

    private ChatEntryViewModel CreateEntryViewModel(CopilotChatEntry entry) => entry switch
    {
        CopilotChatMessage message => CreateMessageViewModel(message),
        CopilotChatNotice notice when _workTaskController is { } controller => new NoticeItemViewModel
        (
            notice, RetryChatCommand, controller.HasChatContinuation(notice)
        ),
        CopilotChatNotice notice => new NoticeItemViewModel(notice),
        _ => throw new ArgumentException(nameof(entry)),
    };

    private MessageItemViewModel CreateMessageViewModel(CopilotChatMessage message)
    {
        var item = new MessageItemViewModel(message);
        item.CreateSessionFromSnapshotRequested += OnCreateSessionFromSnapshotRequested;
        item.SpeakPlainlyRequested += OnSpeakPlainlyRequested;
        return item;

        void OnCreateSessionFromSnapshotRequested(object? sender, EventArgs e)
        {
            _ = CreateSessionFromSnapshotAsync();
        }

        async Task CreateSessionFromSnapshotAsync()
        {
            if (_workTaskController?.CanChangeSession != true || _subscribedSession is null) return;
            CopilotChatSession sourceSession = _subscribedSession;
            try
            {
                await _workTaskController.CreateSessionFromSnapshotAsync(sourceSession, item.Message);
            }
            catch (Exception exception)
            {
                sourceSession.Logger.LogDiagnostic("[ChatViewModel][CreateSessionFromSnapshot]",
                    $"SessionId={sourceSession.SessionId}; SnapshotId={item.Message.SessionSnapshotId}", exception);
                await AddSystemMessageAsync(sourceSession, Lang.Current.History.OperationFailed, CopilotChatNoticeLevel.Error);
            }
        }

        void OnSpeakPlainlyRequested(object? sender, EventArgs e)
        {
            _ = SpeakPlainlyAsync();
        }

        async Task SpeakPlainlyAsync()
        {
            CopilotChatSession? sourceSession = _subscribedSession;
            try
            {
                if (sourceSession is null || sourceSession.SessionId == Guid.Empty ||
                    _workTaskController is null || _chatManager is null)
                {
                    throw new InvalidOperationException(Lang.Current.Chat.SpeakPlainly.NoSession);
                }

                var session = await _workTaskController.LoadSessionAsync(sourceSession.SessionId);
                var resolver = _chatManager.AgentApiEndpointManager;
                var messageContext = await _chatManager.CreateManualSendMessageContextAsync();
                if (!ReferenceEquals(sourceSession, _subscribedSession)) return;
                await SpeakPlainlyChat.RunAsync(messageContext, session, resolver);
            }
            catch (Exception exception)
            {
                (sourceSession?.Logger).LogDiagnostic("[ChatViewModel][SpeakPlainly]", $"SessionId={sourceSession?.SessionId}", exception);
                if (ReferenceEquals(sourceSession, _subscribedSession))
                {
                    var notice = new CopilotChatNotice(Lang.Format(Lang.Current.Chat.SpeakPlainly.Failed, exception.Message),
                        CopilotChatNoticeLevel.Error);
                    Messages.Add(CreateEntryViewModel(notice));
                    OnPropertyChanged(nameof(ShowWelcome));
                }
            }
        }
    }

    private async Task ContinueChatAsync(CopilotChatNotice? notice)
    {
        if (AttachedWorkTask is null || _workTaskController is null || notice is null) return;
        _runStatusText = Lang.Current.Chat.Running;
        OnPropertyChanged(nameof(StatusText));
        try
        {
            await _workTaskController.ContinueChatAsync(notice).ConfigureAwait(true);
            _runStatusText = null;
        }
        catch (OperationCanceledException)
        {
            _runStatusText = Lang.Current.Chat.Stopped;
        }
        catch (Exception exception)
        {
            _runStatusText = FormatRunFailure(exception);
        }
        finally
        {
            OnPropertyChanged(nameof(StatusText));
        }
    }

    private async Task AddSystemMessageAsync
    (
        CopilotChatSession? session, string content,
        CopilotChatNoticeLevel level = CopilotChatNoticeLevel.Information
    )
    {
        if (session is null) return;
        var notice = new CopilotChatNotice(content, level);
        try
        {
            if (_workTaskController is null) await session.AddEntryAsync(notice);
            else await _workTaskController.AddNoticeAsync(session, notice);
        }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[ChatViewModel][AddNotice]", $"SessionId={session.SessionId}", error);
            if (session != _subscribedSession) return;
            _runStatusText = Lang.Current.History.OperationFailed;
            OnPropertyChanged(nameof(StatusText));
        }
    }
}