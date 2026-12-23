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
    private readonly AbilityCatalog? _abilityCatalog;
    internal CodingWorkTaskRuntime? Runtime { get; }
    private readonly WorkspaceChangedFilesProjection? _changedFiles;
    private string _modelStatusText;
    private CopilotChatSession? _subscribedSession;
    private LanguageModelOptionViewModel? _selectedModel;
    private AbilityOptionViewModel? _selectedAbility;
    private string _inputText = string.Empty;
    private bool _isAppendPending;
    private string _editedSessionTitle = string.Empty;
    private string? _runStatusText;
    private bool _isResponsesApiEnabled;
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
        notice => notice is not null && _workTaskController?.CanContinueChat(notice) == true
    );

    /// <summary>
    /// 初始化尚未接入模型发送的聊天视图骨架。
    /// </summary>
    public ChatViewModel()
    {
        _modelStatusText = Lang.Current.App.Initializing;
        SendCommand = new SimpleCommand(static () => { }, static () => false);
        CompressConversationCommand = new SimpleCommand(static () => { }, static () => false);
        StopCommand = new SimpleCommand(static () => { }, static () => false);
        StopLanguageServerCommand = new SimpleCommand(static () => { }, static () => false);
        ApplyWorkspaceCommand = new SimpleCommand(static () => { }, static () => false);
        PendingImages.CollectionChanged += OnPendingImagesCollectionChanged;
        InitializeReasoningEfforts();
        RebuildAbilities();
    }

    internal ChatViewModel
    (
        CopilotChatManager chatManager,
        CodingWorkTaskController workTaskController,
        string statusText
    )
    {
        ArgumentNullException.ThrowIfNull(chatManager);
        ArgumentNullException.ThrowIfNull(workTaskController);
        _chatManager = chatManager;
        _workTaskController = workTaskController;
        _modelStatusText = statusText;
        SendCommand = new SimpleAsyncCommand(SendAsync, () => CanSend, allowConcurrentExecutions: true);
        CompressConversationCommand = new SimpleAsyncCommand(CompressConversationAsync, () => CanCompressConversation);
        StopCommand = new SimpleAsyncCommand(workTaskController.StopActiveRunByUserAsync, () => IsRunning);
        StopLanguageServerCommand = new SimpleAsyncCommand(StopLanguageServerAsync, () => CanStopLanguageServer);
        ApplyWorkspaceCommand = new SimpleCommand(static () => { }, static () => false);
        _chatManager.PropertyChanged += OnChatManagerPropertyChanged;
        _workTaskController.StateChanged += OnWorkTaskControllerStateChanged;
        PendingImages.CollectionChanged += OnPendingImagesCollectionChanged;
        InitializeAvailableModels();
        InitializeReasoningEfforts();
        RebuildAbilities();
        AttachSession(_chatManager.SelectedSession);
    }

    internal ChatViewModel
    (
        CopilotChatManager chatManager,
        CodingWorkTaskController workTaskController,
        CodingWorkspaceController workspaceController,
        string statusText,
        AbilityCatalog? abilityCatalog = null
    )
    {
        ArgumentNullException.ThrowIfNull(chatManager);
        ArgumentNullException.ThrowIfNull(workTaskController);
        ArgumentNullException.ThrowIfNull(workspaceController);
        _chatManager = chatManager;
        _workTaskController = workTaskController;
        _workspaceController = workspaceController;
        _abilityCatalog = abilityCatalog;
        _modelStatusText = statusText;
        SendCommand = new SimpleAsyncCommand(SendAsync, () => CanSend, allowConcurrentExecutions: true);
        CompressConversationCommand = new SimpleAsyncCommand(CompressConversationAsync, () => CanCompressConversation);
        StopCommand = new SimpleAsyncCommand(workTaskController.StopActiveRunByUserAsync, () => IsRunning);
        StopLanguageServerCommand = new SimpleAsyncCommand(StopLanguageServerAsync, () => CanStopLanguageServer);
        ApplyWorkspaceCommand = new SimpleAsyncCommand(ApplyWorkspaceAsync, () => CanApplyWorkspace);
        _chatManager.PropertyChanged += OnChatManagerPropertyChanged;
        _workTaskController.StateChanged += OnWorkTaskControllerStateChanged;
        _workspaceController.PropertyChanged += OnWorkspaceControllerPropertyChanged;
        if (_abilityCatalog is not null)
        {
            _abilityCatalog.Changed += OnAbilityCatalogChanged;
        }

        PendingImages.CollectionChanged += OnPendingImagesCollectionChanged;
        InitializeAvailableModels();
        InitializeReasoningEfforts();
        RebuildAbilities();
        AttachSession(_chatManager.SelectedSession);
    }

    internal ChatViewModel(CodingWorkTaskRuntime runtime, AbilityCatalog? abilityCatalog = null)
        : this
        (
            runtime.ChatManager, runtime.Controller, runtime.WorkspaceController, runtime.ModelDisplayName,
            abilityCatalog
        )
    {
        Runtime = runtime;
        _changedFiles = new WorkspaceChangedFilesProjection(runtime.CodingAgent.FileChangeRecorder);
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
    public ObservableCollection<ReasoningEffortOptionViewModel> AvailableReasoningEfforts { get; } = [];

    /// <summary>
    /// 获取或设置当前思考强度。
    /// </summary>
    public ReasoningEffortOptionViewModel? SelectedReasoningEffort
    {
        get => AvailableReasoningEfforts.FirstOrDefault(option => option.Value == RunOptions.ReasoningEffort);
        set
        {
            if (value is not null && AvailableReasoningEfforts.Contains(value))
            {
                if (RunOptions.ReasoningEffort != value.Value)
                {
                    RunOptions.ReasoningEffort = value.Value;
                    OnPropertyChanged();
                }
            }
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
            if (value is null || !AvailableModels.Contains(value) || !SetField(ref _selectedModel, value))
            {
                return;
            }

            if (_chatManager is not null)
            {
                _chatManager.AgentApiEndpointManager.PrimaryModel = value.Model;
                _modelStatusText = Localizations.Lang.Format(Lang.Current.Chat.Model.Current, value.DisplayName);
                OnPropertyChanged(nameof(StatusText));
            }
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
    public CodingChatRunOptions RunOptions { get; } = new() { EnableAutomaticCompression = false };

    /// <summary>
    /// 获取或设置下一次新运行是否选择 Responses API；当前仅用于界面选择。
    /// </summary>
    public bool IsResponsesApiEnabled
    {
        get => _isResponsesApiEnabled;
        set => SetField(ref _isResponsesApiEnabled, value);
    }

    /// <summary>
    /// 获取发送命令。
    /// </summary>
    public ICommand SendCommand { get; }

    /// <summary>有效消息准备完成、即将提交发送时发生。</summary>
    public event EventHandler? MessageSending;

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
    public bool CanCompressConversation => _workTaskController?.CanCompressConversation == true;

    /// <summary>
    /// 获取当前是否可以停止 Roslyn Language Server。
    /// </summary>
    public bool CanStopLanguageServer => _workTaskController is not null && !IsRunning && !IsCompressing;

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
        get => _workspaceController?.WorkspaceInput ?? string.Empty;
        set
        {
            if (_workspaceController is not null)
            {
                _workspaceController.WorkspaceInput = value;
            }
        }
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
    public bool CanApplyWorkspace => _workspaceController is not null && !IsChangingWorkspace;

    private void InitializeReasoningEfforts()
    {
        Lang.Current.PropertyChanged += OnLanguageChanged;
        RebuildReasoningEfforts();
    }

    private void RebuildReasoningEfforts()
    {
        AvailableReasoningEfforts.Clear();
        foreach (var option in ReasoningEffortOptionViewModel.CreateOptions())
            AvailableReasoningEfforts.Add(option);
        OnPropertyChanged(nameof(SelectedReasoningEffort));
    }

    private void InitializeAvailableModels()
    {
        RefreshAvailableModels();
    }

    internal void RefreshAvailableModels(string? preferredModelDisplayName = null)
    {
        if (_chatManager is null)
        {
            return;
        }

        preferredModelDisplayName ??= _selectedModel?.DisplayName;
        AvailableModels = _chatManager.AgentApiEndpointManager.GetSupportedModels()
            .Select(model => new LanguageModelOptionViewModel(model)).ToArray();

        LanguageModelOptionViewModel? selectedModel = AvailableModels.FirstOrDefault
            (option => string.Equals(option.DisplayName, preferredModelDisplayName, StringComparison.Ordinal));
        selectedModel ??= AvailableModels.FirstOrDefault
            (option => ReferenceEquals(option.Model, _chatManager.AgentApiEndpointManager.PrimaryModel));

        _selectedModel = selectedModel;
        if (selectedModel is not null)
        {
            _chatManager.AgentApiEndpointManager.PrimaryModel = selectedModel.Model;
            _modelStatusText = Localizations.Lang.Format(Lang.Current.Chat.Model.Current, selectedModel.DisplayName);
        }
        else
        {
            _modelStatusText = Lang.Current.Chat.Model.Empty;
        }

        OnPropertyChanged(nameof(AvailableModels));
        OnPropertyChanged(nameof(SelectedModel));
        OnPropertyChanged(nameof(StatusText));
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

    private void OnWorkspaceControllerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodingWorkspaceController.WorkspaceInput))
        {
            OnPropertyChanged(nameof(WorkspaceInput));
        }
        else if (e.PropertyName == nameof(CodingWorkspaceController.NextRunWorkspacePath))
        {
            OnPropertyChanged(nameof(NextRunWorkspacePath));
        }
        else if (e.PropertyName == nameof(CodingWorkspaceController.StatusText))
        {
            OnPropertyChanged(nameof(WorkspaceStatusText));
        }
        else if (e.PropertyName == nameof(CodingWorkspaceController.IsChangingWorkspace))
        {
            OnPropertyChanged(nameof(IsChangingWorkspace));
            OnPropertyChanged(nameof(CanApplyWorkspace));
            RaiseCommandCanExecuteChanged();
        }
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
            await (session?.Logger).TryLogDiagnosticAsync("[ChatViewModel][ChangeWorkspace]", message);
            await AddSystemMessageAsync(session, message).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            await (session?.Logger).TryLogDiagnosticAsync("[ChatViewModel][ChangeWorkspace]", "工作路径切换失败。", exception);
            await AddSystemMessageAsync
                (session, Localizations.Lang.Format(Lang.Current.Workspace.Failed, exception.Message)).ConfigureAwait
                (true);
        }
    }

    internal Task<WorkspaceChangeResult> ChangeWorkspaceAsync(string? path, CancellationToken cancellationToken = default)
    {
        if (!CanApplyWorkspace || _workspaceController is null)
        {
            throw new InvalidOperationException("当前无法应用工作路径。");
        }

        return _workspaceController.ChangeWorkspaceAsync(path, cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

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
            _workspaceController.PropertyChanged -= OnWorkspaceControllerPropertyChanged;
        }

        if (_abilityCatalog is not null)
        {
            _abilityCatalog.Changed -= OnAbilityCatalogChanged;
        }

        _changedFiles?.Dispose();
        Lang.Current.PropertyChanged -= OnLanguageChanged;
        DetachSession();
        ClearMessages();
        PendingImages.CollectionChanged -= OnPendingImagesCollectionChanged;
        PendingImages.Clear();
        _isDisposed = true;
    }

    private void OnWorkTaskControllerStateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanSend));
        OnPropertyChanged(nameof(CanCompressConversation));
        OnPropertyChanged(nameof(CanStopLanguageServer));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsCompressing));
        OnPropertyChanged(nameof(IsFinalizing));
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
        if (_workTaskController is null || !CanCompressConversation)
        {
            return;
        }

        CopilotChatSession? session = _subscribedSession;
        _runStatusText = Lang.Current.Chat.Compression.InProgress;
        OnPropertyChanged(nameof(StatusText));
        try
        {
            ICodingChatRunner runner = SelectRunner(_workTaskController);
            if (!await _workTaskController.CompressConversationAsync(compressionRequest, runner).ConfigureAwait(true))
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
            _runStatusText = Localizations.Lang.Format(Lang.Current.Chat.Compression.Failed, exception.Message);
        }
        finally
        {
            OnPropertyChanged(nameof(StatusText));
        }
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

        CopilotChatSession? session = _subscribedSession;
        string loopPrompt = expandedInput;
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
                RunOptions.LanguageTag = Lang.Current.IetfLanguageTag;
                await _workTaskController
                    .RunLoopIterationAsync(loopPrompt, RunOptions, LoopOptions, runner: SelectRunner(_workTaskController))
                    .ConfigureAwait(true);
            }
            else
            {
                await SendMessageAsync(contents).ConfigureAwait(true);

                if (!isInterruption && session is not null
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
            _runStatusText = Localizations.Lang.Format(Lang.Current.Chat.RunFailed, exception.Message);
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

    internal Task SendMessageAsync(IReadOnlyList<AIContent> contents, CancellationToken cancellationToken = default)
    {
        var controller = _workTaskController ?? throw new InvalidOperationException("任务运行时尚未初始化。");
        RunOptions.LanguageTag = Lang.Current.IetfLanguageTag;
        return controller.SendMessageAsync(contents, RunOptions, SelectRunner(controller), cancellationToken);
    }

    private ICodingChatRunner SelectRunner(CodingWorkTaskController controller) => IsResponsesApiEnabled
        ? (Runtime ?? throw new InvalidOperationException("任务运行时尚未初始化。")).ResponsesRunner
        : Runtime?.CodingRunner ?? controller.CodingRunner;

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

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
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
        if (UiThreadDispatcher.CheckAccess())
        {
            RebuildAbilities();
        }
        else
        {
            UiThreadDispatcher.Post(RebuildAbilities);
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
            _ = (_subscribedSession?.Logger).TryLogDiagnosticAsync("[ChatViewModel][GenerateSessionTitle]", "生成会话标题失败。", exception);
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
        => _workTaskController is not null
           && !string.IsNullOrWhiteSpace(EditedSessionTitle)
           && !string.Equals(EditedSessionTitle.Trim(), CurrentSessionTitle, StringComparison.Ordinal);

    private async Task UpdateSessionTitleAsync()
    {
        if (_workTaskController is null)
        {
            return;
        }

        await _workTaskController.RenameSessionAsync(CurrentSessionId, EditedSessionTitle).ConfigureAwait(true);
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
                await sourceSession.Logger.TryLogDiagnosticAsync("[ChatViewModel][CreateSessionFromSnapshot]",
                    $"从快照创建会话失败。SnapshotId={item.Message.SessionSnapshotId}", exception);
                try
                {
                    await AddSystemMessageAsync(sourceSession, Lang.Current.History.OperationFailed, CopilotChatNoticeLevel.Error);
                }
                catch (Exception noticeException)
                {
                    await sourceSession.Logger.TryLogDiagnosticAsync("[ChatViewModel][CreateSessionFromSnapshotNotice]", "添加会话通知失败。", noticeException);
                    _runStatusText = Lang.Current.History.OperationFailed;
                    OnPropertyChanged(nameof(StatusText));
                }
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
        if (_workTaskController is null || notice is null) return;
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
            _runStatusText = Localizations.Lang.Format(Lang.Current.Chat.RunFailed, exception.Message);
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
        if (_workTaskController is not null)
        {
            await _workTaskController.AddNoticeAsync(session, notice);
        }
        else
        {
            // 兜底处理：如果工作任务控制器尚未初始化，则直接将系统消息添加到会话中。
            await session.AddEntryAsync(notice);
        }
    }
}