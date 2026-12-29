using AgentLib.Logging.Sessions;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Coding.Tools;
using AgentLib.Logging;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Exceptions;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.Workspace;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

internal sealed class CodingWorkTaskController
{
    private readonly CopilotChatManager _chatManager;
    private readonly ICodingChatSessionStore _sessionStore;
    private readonly ICodingChatRunner _chatRunner;
    private ICodingChatRunner? _activeRunner;
    private readonly CodingWorkspaceController _workspaceController;
    private readonly CodingAgent _codingAgent;
    private readonly TimeProvider _timeProvider;
    private readonly ISessionCopilotChatLogger? _processLogger;
    private readonly CodingChatSettingsService? _settingsService;
    internal CodingAgentWorkTask? WorkTask { get; private set; }
    private CancellationTokenSource? _activeOperationCancellationTokenSource;
    private CancellationToken? _userStoppedRunToken;
    private CodingWorkTaskOperationState _operationState;
    private TaskCompletionSource? _operationCompletion;
    private FailedChatRun? _failedChatRun;

    private sealed record FailedChatRun(CopilotChatNotice Notice, CodingToolContext ToolContext,
        CodingAgentChatRunner Runner, CopilotChatMessage Assistant);

    internal CodingWorkTaskController
    (
        CopilotChatManager chatManager,
        ICodingChatSessionStore sessionStore,
        ICodingChatRunner chatRunner,
        CodingWorkspaceController workspaceController,
        CodingAgent codingAgent,
        TimeProvider? timeProvider = null,
        ISessionCopilotChatLogger? processLogger = null,
        CodingChatSettingsService? settingsService = null
    )
    {
        ArgumentNullException.ThrowIfNull(chatManager);
        ArgumentNullException.ThrowIfNull(sessionStore);
        ArgumentNullException.ThrowIfNull(chatRunner);
        ArgumentNullException.ThrowIfNull(workspaceController);
        ArgumentNullException.ThrowIfNull(codingAgent);
        _chatManager = chatManager;
        _sessionStore = sessionStore;
        _chatRunner = chatRunner;
        _workspaceController = workspaceController;
        _codingAgent = codingAgent;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _processLogger = processLogger;
        _settingsService = settingsService;
        AddOrUpdateSummary(_chatManager.SelectedSession, insertAtTop: true);
    }

    internal ICodingChatRunner CodingRunner => _chatRunner;

    public event EventHandler? StateChanged;

    public ObservableCollection<CopilotChatSessionSummary> Sessions { get; } = [];

    public Guid SelectedSessionId => _chatManager.SelectedSession.SessionId;

    public bool CanChangeSession => !HasActiveOperation;

    public bool CanSend => !HasActiveOperation || IsRunActive;

    public bool CanCompressConversation => !HasActiveOperation;

    public bool IsCompressionActive => _operationState is CodingWorkTaskOperationState.Compressing
        or CodingWorkTaskOperationState.LoopCompressing;

    public bool IsRunActive => _operationState is CodingWorkTaskOperationState.Running
        or CodingWorkTaskOperationState.LoopRunning;

    public bool IsLoopActive => _operationState is CodingWorkTaskOperationState.LoopRunning
        or CodingWorkTaskOperationState.LoopCompressing
        or CodingWorkTaskOperationState.LoopFinalizing
        or CodingWorkTaskOperationState.LoopWaitingToRetry;

    public bool IsFinalizing => _operationState is CodingWorkTaskOperationState.Finalizing
        or CodingWorkTaskOperationState.LoopFinalizing;

    internal CodingWorkTaskOperationState OperationState => _operationState;

    internal void SetWorkTask(CodingAgentWorkTask task)
    {
        WorkTask = task;
        ApplyWorkTaskMetadata(_chatManager.SelectedSession);
        AddOrUpdateSummary(_chatManager.SelectedSession, insertAtTop: false);
    }

    private readonly HashSet<Guid> _deletedSessionIds = [];

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var originalSummaries = Sessions.ToDictionary(summary => summary.SessionId);
        var knownIds = originalSummaries.Keys.ToHashSet();
        var summaries = new Dictionary<Guid, CopilotChatSessionSummary>();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        await foreach (CopilotChatSessionSummary summary in _sessionStore.EnumerateSessionsAsync(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (summaries.TryAdd(summary.SessionId, summary)
                && !_deletedSessionIds.Contains(summary.SessionId)
                && !_chatManager.ChatSessions.Any(session => session.SessionId == summary.SessionId))
            {
                if (knownIds.Add(summary.SessionId))
                {
                    Sessions.Add(summary);
                }
            }

            if (stopwatch.ElapsedMilliseconds >= 50)
            {
                await Task.Delay(1, cancellationToken);
                stopwatch.Restart();
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var loadedIds = _chatManager.ChatSessions.Select(session => session.SessionId).ToHashSet();
        for (int index = Sessions.Count - 1; index >= 0; index--)
        {
            Guid id = Sessions[index].SessionId;
            if (loadedIds.Contains(id)) continue;
            if (!summaries.TryGetValue(id, out var summary)) Sessions.RemoveAt(index);
            else if (originalSummaries.TryGetValue(id, out var original)
                && ReferenceEquals(Sessions[index], original) && original != summary) Sessions[index] = summary;
        }
    }

    internal Task<IReadOnlyList<CopilotChatSessionSummary>> LoadSessionSummariesAsync
    (
        CancellationToken cancellationToken = default
    )
        => _sessionStore.ListSessionsAsync(cancellationToken);

    internal void AddSessionSummaries(IReadOnlyList<CopilotChatSessionSummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        var knownIds = Sessions.Select(summary => summary.SessionId).ToHashSet();
        knownIds.UnionWith(_chatManager.ChatSessions.Select(session => session.SessionId));
        foreach (CopilotChatSessionSummary summary in summaries)
        {
            if (!_deletedSessionIds.Contains(summary.SessionId) && knownIds.Add(summary.SessionId))
            {
                Sessions.Add(summary);
            }
        }
    }

    public async Task RenameSessionAsync(Guid sessionId, string title, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        CopilotChatSession session = _chatManager.ChatSessions.FirstOrDefault(item => item.SessionId == sessionId)
                                     ?? await _sessionStore.LoadSessionAsync(sessionId, cancellationToken);
        await RenameSessionAsync(session, title, cancellationToken);
    }

    internal async Task RenameSessionAsync(CopilotChatSession session, string title, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        string previousTitle = session.Title;
        try
        {
            session.SetTitle(title.Trim());
            if (!HasActiveOperation)
            {
                await _sessionStore.SaveSessionAsync(session, cancellationToken);
            }
            AddOrUpdateSummary(session, insertAtTop: false);
        }
        catch
        {
            session.SetTitle(previousTitle);
            throw;
        }
    }

    public async Task CreateNewSessionAsync(CancellationToken cancellationToken = default)
    {
        EnsureCanChangeSession();
        cancellationToken.ThrowIfCancellationRequested();
        CopilotChatSession previousSession = _chatManager.SelectedSession;
        AddOrUpdateSummary(previousSession, insertAtTop: false);
        _chatManager.CreateNewSession();
        WorkTask?.Runtime?.ClearPendingSession();
        ApplyWorkTaskMetadata(_chatManager.SelectedSession);
        AddOrUpdateSummary(_chatManager.SelectedSession, insertAtTop: true);
        OnStateChanged();
        if (!ReferenceEquals(previousSession, _chatManager.SelectedSession))
        {
            await SaveAndUnloadSessionAsync(previousSession);
        }
    }

    public async Task OpenSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        EnsureCanChangeSession();
        if (SelectedSessionId == sessionId) return;

        CopilotChatSession session;
        try
        {
            session = _chatManager.ChatSessions.FirstOrDefault(item => item.SessionId == sessionId)
                ?? await _sessionStore.LoadSessionAsync(sessionId, cancellationToken);
            await ChangeSessionWorkspaceAsync(session.WorkspacePath, cancellationToken);
        }
        catch
        {
            await TryAddSessionOperationNoticeAsync();
            throw;
        }

        await SelectSessionAsync(session);
        WorkTask?.Runtime?.ClearPendingSession();
    }

    internal async Task<WorkspaceChangeResult> ChangeSessionWorkspaceAsync(string? path, CancellationToken cancellationToken)
    {
        var previousPath = _workspaceController.NextRunWorkspacePath;
        try { return await _workspaceController.ChangeWorkspaceAsync(path, cancellationToken); }
        finally
        {
            if (WorkTask is { } task && previousPath != _workspaceController.NextRunWorkspacePath)
                await task.SaveConfigurationAsync();
        }
    }

    // 恢复任务时沿用任务的工作目录，而不是上次对话时的目录。
    internal async Task ResumeSessionAsync(Guid sessionId)
    {
        CopilotChatSession session;
        try
        {
            session = await _sessionStore.LoadSessionAsync(sessionId);
        }
        catch (System.IO.FileNotFoundException)
        {
            // 空会话没有历史文件，继续使用初始会话。
            return;
        }
        catch (Exception exception)
        {
            _chatManager.SelectedSession.Logger.LogDiagnostic("[CodingWorkTaskController][ResumeSession]",
                $"WorkTaskId={WorkTask?.Id}; SessionId={sessionId}", exception);
            throw;
        }

        await SelectSessionAsync(session);
    }

    private async Task SelectSessionAsync(CopilotChatSession session)
    {
        var previous = _chatManager.SelectedSession;
        if (previous.SessionId == session.SessionId) return;

        AddOrUpdateSummary(previous, insertAtTop: false);
        ApplyWorkTaskMetadata(session);
        var selected = _chatManager.AddSession(session, select: true);
        AddOrUpdateSummary(selected, insertAtTop: false);
        OnStateChanged();
        await SaveAndUnloadSessionAsync(previous);
    }

    internal Task<CopilotChatSession> LoadSessionAsync(Guid sessionId)
        => _sessionStore.LoadSessionAsync(sessionId);

    /// <summary>从指定源会话快照创建、保存并选中新会话。</summary>
    public async Task CreateSessionFromSnapshotAsync(CopilotChatSession sourceSession, CopilotChatMessage message,
        CancellationToken cancellationToken = default)
    {
        EnsureCanChangeSession();
        CopilotChatSession newSession = await _sessionStore
            .CreateSessionFromSnapshotAsync(sourceSession, message, cancellationToken);
        ApplyWorkTaskMetadata(newSession);
        await ChangeSessionWorkspaceAsync(newSession.WorkspacePath, cancellationToken);
        await _sessionStore.SaveSessionAsync(newSession, cancellationToken);

        CopilotChatSession previousSession = _chatManager.SelectedSession;
        AddOrUpdateSummary(previousSession, insertAtTop: false);
        _chatManager.AddSession(newSession, select: true);
        WorkTask?.Runtime?.ClearPendingSession();
        AddOrUpdateSummary(newSession, insertAtTop: true);
        OnStateChanged();
        await SaveAndUnloadSessionAsync(previousSession);
    }

    private async Task SaveAndUnloadSessionAsync(CopilotChatSession session)
    {
        if (CopilotChatManager.IsEmptySession(session))
        {
            var summary = Sessions.FirstOrDefault(item => item.SessionId == session.SessionId);
            if (summary is not null) Sessions.Remove(summary);
        }
        else
        {
            try
            {
                await _sessionStore.SaveSessionAsync(session, CancellationToken.None);
            }
            catch (Exception exception)
            {
                session.Logger.LogDiagnostic("[CodingWorkTaskController][SaveAndUnloadSession]", "保存会话失败。", exception);
                await TryAddSessionOperationNoticeAsync();
                return;
            }
        }

        if (!ReferenceEquals(session, _chatManager.SelectedSession))
        {
            _chatManager.RemoveSession(session);
        }
    }

    private async Task TryAddSessionOperationNoticeAsync()
    {
        try
        {
            await AddNoticeAsync(_chatManager.SelectedSession,
                new CopilotChatNotice(Lang.Current.History.OperationFailed, CopilotChatNoticeLevel.Error));
        }
        catch (Exception exception)
        {
            _chatManager.SelectedSession.Logger.LogDiagnostic("[CodingWorkTaskController][SessionOperationNotice]", "添加会话通知失败。", exception);
        }
    }

    public async Task DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        EnsureCanChangeSession();
        CopilotChatSession? session = _chatManager.ChatSessions.FirstOrDefault(item => item.SessionId == sessionId);
        await _sessionStore.DeleteSessionAsync(sessionId, cancellationToken);
        _deletedSessionIds.Add(sessionId);
        if (WorkTask?.Runtime is { } runtime && runtime.LastSessionId == sessionId) runtime.ClearPendingSession();

        if (session is not null)
        {
            _chatManager.RemoveSession(session);
        }

        CopilotChatSessionSummary? summary = Sessions.FirstOrDefault(item => item.SessionId == sessionId);
        if (summary is not null)
        {
            Sessions.Remove(summary);
        }

        AddOrUpdateSummary(_chatManager.SelectedSession, insertAtTop: true);
        OnStateChanged();
    }

    public async Task SendMessageAsync
    (
        string prompt,
        CodingChatRunOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            throw new ArgumentException("消息内容不能为空。", nameof(prompt));
        }

        await SendMessageAsync
        (
            [new TextContent(prompt)],
            options,
            cancellationToken: cancellationToken
        );
    }

    public async Task SendMessageAsync
    (
        IReadOnlyList<AIContent> contents,
        CodingChatRunOptions? options = null,
        ICodingChatRunner? runner = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(contents);
        var runContents = new List<AIContent>(contents);
        if (runContents.Count == 0)
        {
            throw new ArgumentException("消息内容不能为空。", nameof(contents));
        }

        if (IsRunActive)
        {
            var activeRunner = _activeRunner ?? throw new InvalidOperationException("当前运行尚未就绪。");
            var session = _chatManager.SelectedSession;
            try
            {
                await activeRunner.InjectMessageAsync(runContents, cancellationToken);
            }
            catch (Exception exception)
            {
                session.Logger.LogDiagnostic("[CodingWorkTaskController][Interrupt]",
                    $"SessionId={session.SessionId}; WorkTaskId={WorkTask?.Id}", exception);
                throw;
            }

            return;
        }

        if (HasActiveOperation)
        {
            throw new InvalidOperationException("当前任务已有活动操作。");
        }

        var toolContext = CaptureToolContext(options ?? CodingChatRunOptions.Default);
        using CancellationTokenSource operationCancellationTokenSource =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _activeOperationCancellationTokenSource = operationCancellationTokenSource;
        _activeRunner = runner ?? _chatRunner;
        try
        {
            await RunSingleMessageAsync
            (
                _activeRunner,
                runContents,
                toolContext,
                operationCancellationTokenSource.Token
            );
        }
        finally
        {
            if (ReferenceEquals(_activeOperationCancellationTokenSource, operationCancellationTokenSource))
            {
                _activeOperationCancellationTokenSource = null;
            }
            UpdateOperationState(default);
        }
    }

    internal async Task TryGenerateSessionTitleAsync(CopilotChatSession session)
    {
        await Task.Yield();
        try
        {
            await _chatManager.GenerateSessionTitleAsync(session);
            if (_deletedSessionIds.Contains(session.SessionId))
            {
                return;
            }

            if (!IsRunActive || !ReferenceEquals(session, _chatManager.SelectedSession))
            {
                await SaveSessionAsync(session);
            }
            AddOrUpdateSummary(session, insertAtTop: false);
        }
        catch (Exception exception)
        {
            session.Logger.LogDiagnostic("[CodingWorkTaskController][GenerateSessionTitle]", $"SessionId={session.SessionId}", exception);
        }
    }

    internal bool HasChatContinuation(CopilotChatNotice notice)
        => _failedChatRun is { } failed && ReferenceEquals(failed.Notice, notice)
            && ReferenceEquals(failed.ToolContext.Session, _chatManager.SelectedSession);

    internal bool CanContinueChat(CopilotChatNotice notice)
        => !HasActiveOperation && HasChatContinuation(notice);

    internal async Task ContinueChatAsync(CopilotChatNotice notice)
    {
        if (!CanContinueChat(notice) || _failedChatRun is not { } failed) return;
        _failedChatRun = null;
        using var cancellation = new CancellationTokenSource();
        _activeOperationCancellationTokenSource = cancellation;
        _activeRunner = failed.Runner;
        try
        {
            await RunSingleMessageAsync(failed.Runner, [], failed.ToolContext, cancellation.Token, failed);
        }
        finally
        {
            _activeOperationCancellationTokenSource = null;
            UpdateOperationState(default);
        }
    }

    /// <summary>
    /// 将通知添加到会话，并在当前没有活动操作时持久化会话。
    /// </summary>
    /// <remarks>当不存在活动操作时，会在添加通知后保存会话。</remarks>
    /// <param name="session">要写入通知的聊天会话。</param>
    /// <param name="notice">要添加到会话的通知条目。</param>
    /// <returns>表示异步操作的任务。</returns>
    internal async Task AddNoticeAsync(CopilotChatSession session, CopilotChatNotice notice)
    {
        await session.AddEntryAsync(notice);
        if (!HasActiveOperation) await SaveSessionAsync(session);
    }

    internal Task SaveSessionAsync(CopilotChatSession session) => _sessionStore.SaveSessionAsync(session, CancellationToken.None);

    private CodingToolContext CaptureToolContext(CodingChatRunOptions options) => new()
    {
        Application = WorkTask?.Application,
        Session = _chatManager.SelectedSession,
        WorkspacePath = _workspaceController.NextRunWorkspacePath,
        Options = options,
        Settings = _settingsService?.AppliedShellSettings,
        HttpClient = _chatManager.AgentApiEndpointManager.HttpClient,
    };

    private async Task RunSingleMessageAsync
    (
        ICodingChatRunner chatRunner,
        IReadOnlyList<AIContent> runContents,
        CodingToolContext toolContext,
        CancellationToken cancellationToken,
        FailedChatRun? continuation = null
    )
    {
        AdvanceOperationState(CodingWorkTaskOperationState.Running);
        _failedChatRun = null;
        CopilotChatSession session = toolContext.Session;
        session.WorkspacePath = toolContext.WorkspacePath;
        CodingChatRunOptions options = toolContext.Options;
        ApplyWorkTaskMetadata(session);
        string? prompt = WorkTask?.Info.WorkTaskAgent?.SystemPrompt;
        if (continuation is null && !string.IsNullOrWhiteSpace(prompt) && CopilotChatManager.IsEmptySession(session))
        {
            runContents = [new TextContent(prompt + "\n\n---\n\n"), .. runContents];
        }

        session.Logger.LogDiagnostic("[CodingWorkTaskController][Run]",
            $"WorkTaskId={session.WorkTaskId}; SessionId={session.SessionId}; WorkspacePath={session.WorkspacePath}; EnableAutomaticCompression={options.EnableAutomaticCompression}; EnableDotNetRun={options.EnableDotNetRun}; ReasoningEffort={options.ReasoningEffort}; ProcessId={Environment.ProcessId}");
        Exception? runException = null;
        CopilotChatMessage? assistantMessage = continuation?.Assistant;
        try
        {
            ICodingAgentRunResult runResult = continuation is null
                ? await chatRunner.RunAsync(runContents, toolContext, cancellationToken)
                : await continuation.Runner.ContinueAsync(toolContext, continuation.Assistant, cancellationToken);
            assistantMessage = runResult.AssistantChatMessage;
            await runResult.CompletionTask;
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            runException = exception;
            var notice = new CopilotChatNotice(Lang.Current.Chat.Stopped);
            if (_userStoppedRunToken == cancellationToken)
            {
                RegisterChatContinuation(notice, toolContext, chatRunner, assistantMessage);
            }
            await AppendRunNoticeAsync(session, notice);
            session.Logger.LogDiagnostic("[CodingWorkTaskController][Cancel]", $"SessionId={session.SessionId}", exception);
            throw;
        }
        catch (Exception exception)
        {
            runException = exception;
            var notice = new CopilotChatNotice(
                Localizations.Lang.Format(Lang.Current.Chat.RunFailed, exception.Message), CopilotChatNoticeLevel.Error);
            RegisterChatContinuation(notice, toolContext, chatRunner,
                (chatRunner as CodingAgentChatRunner)?.FailedAssistantMessage);
            await AppendRunNoticeAsync(session, notice);
            session.Logger.LogDiagnostic("[CodingWorkTaskController][Run]",
                $"WorkTaskId={WorkTask?.Id}; SessionId={session.SessionId}; State={_operationState}", exception);
            throw;
        }
        finally
        {
            await FinishSessionAsync(session, runException, assistantMessage);
        }
    }

    private static async Task AppendRunNoticeAsync(CopilotChatSession session, CopilotChatNotice notice)
    {
        try { await session.AddEntryAsync(notice); }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[CodingWorkTaskController][RunNotice]", $"SessionId={session.SessionId}", error);
        }
    }

    private async Task FinishSessionAsync(CopilotChatSession session, Exception? operationError, CopilotChatMessage? assistant = null)
    {
        AdvanceOperationState(CodingWorkTaskOperationState.Finalizing);
        if (assistant is not null)
        {
            try { await _sessionStore.SaveSnapshotAsync(session, assistant.SessionSnapshotId, CancellationToken.None); }
            catch (Exception error)
            {
                session.Logger.LogDiagnostic("[CodingWorkTaskController][SaveSnapshot]",
                    $"SessionId={session.SessionId}; SnapshotId={assistant.SessionSnapshotId}", error);
            }
        }

        try { await SaveSessionAsync(session); }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[CodingWorkTaskController][SaveSession]",
                $"WorkTaskId={WorkTask?.Id}; SessionId={session.SessionId}", error);
            if (operationError is null) throw new SessionSaveException(session.SessionId, error);
            return;
        }

        if (WorkTask is { } task)
        {
            task.RememberLastSession();
            try { await task.Application.SaveWorkTasksAsync(task.Id); }
            catch (Exception error)
            {
                session.Logger.LogDiagnostic("[CodingWorkTaskController][SaveWorkTasks]",
                    $"WorkTaskId={task.Id}; SessionId={session.SessionId}", error);
            }
        }

        try { AddOrUpdateSummary(session, insertAtTop: true); }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[CodingWorkTaskController][UpdateSummary]",
                $"SessionId={session.SessionId}", error);
        }
    }

    private void RegisterChatContinuation(CopilotChatNotice notice, CodingToolContext toolContext,
        ICodingChatRunner chatRunner, CopilotChatMessage? assistant)
    {
        if (_operationState == CodingWorkTaskOperationState.Running
            && chatRunner is CodingAgentChatRunner codingRunner
            && assistant is not null && toolContext.Session.AgentSession is not null)
        {
            _failedChatRun = new FailedChatRun(notice, toolContext, codingRunner, assistant);
        }
    }

    public async Task RunLoopIterationAsync
    (
        string prompt,
        CodingChatRunOptions options,
        CodingLoopOptions loopOptions,
        ICodingChatRunner? runner = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(loopOptions);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            throw new ArgumentException("消息内容不能为空。", nameof(prompt));
        }

        if (HasActiveOperation)
        {
            throw new InvalidOperationException("当前任务已有活动操作。");
        }

        using CancellationTokenSource operationCancellationTokenSource =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        long started = _timeProvider.GetTimestamp();
        _activeOperationCancellationTokenSource = operationCancellationTokenSource;
        ICodingChatRunner chatRunner = runner ?? _chatRunner;
        _activeRunner = chatRunner;
        try
        {
            UpdateOperationState(CodingWorkTaskOperationState.LoopRunning);
            long attempts = 0;
            bool HasNextIteration()
            {
                if (loopOptions.MaximumIterations != 0)
                {
                    if (attempts >= loopOptions.MaximumIterations)
                    {
                        return false;
                    }
                }

                if (loopOptions.MaximumDurationMinutes != 0)
                {
                    TimeSpan elapsed = _timeProvider.GetElapsedTime(started);
                    TimeSpan maximumDuration = TimeSpan.FromMinutes(loopOptions.MaximumDurationMinutes);
                    if (elapsed >= maximumDuration)
                    {
                        return false;
                    }
                }

                return true;
            }

            while (HasNextIteration())
            {
                operationCancellationTokenSource.Token.ThrowIfCancellationRequested();
                attempts++;
                try
                {
                    var toolContext = CaptureToolContext(options);
                    await RunSingleMessageAsync(chatRunner, [new TextContent(prompt)], toolContext,
                        operationCancellationTokenSource.Token);
                }
                catch (OperationCanceledException) when (operationCancellationTokenSource.IsCancellationRequested)
                {
                    throw;
                }
                catch (SessionSaveException) { throw; }
                catch (Exception) when (HasNextIteration())
                {
                    UpdateOperationState(CodingWorkTaskOperationState.LoopWaitingToRetry);
                    await Task.Delay(TimeSpan.FromSeconds(10), operationCancellationTokenSource.Token);
                }

                if (!HasNextIteration()) break;
                operationCancellationTokenSource.Token.ThrowIfCancellationRequested();
                switch (loopOptions.ConversationMode)
                {
                    case LoopConversationMode.Compress:
                        if (!await CompressConversationCoreAsync(chatRunner, operationCancellationTokenSource.Token))
                        {
                            throw new InvalidOperationException(Lang.Current.Chat.Loop.CompressionUnavailable);
                        }
                        break;
                    case LoopConversationMode.Restart:
                        var session = _chatManager.SelectedSession;
                        session.ResetModelContext();
                        await _sessionStore.SaveSessionAsync(session, CancellationToken.None);
                        break;
                    case LoopConversationMode.Append:
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(loopOptions.ConversationMode));
                }
            }
        }
        finally
        {
            if (ReferenceEquals(_activeOperationCancellationTokenSource, operationCancellationTokenSource))
            {
                _activeOperationCancellationTokenSource = null;
            }
            UpdateOperationState(default);
        }
    }

    public Task<bool> CompressConversationAsync(CancellationToken cancellationToken = default)
        => CompressConversationAsync(null, cancellationToken: cancellationToken);

    public async Task<bool> CompressConversationAsync(string? compressionRequest,
        ICodingChatRunner? runner = null, CancellationToken cancellationToken = default)
    {
        if (!CanCompressConversation)
        {
            throw new InvalidOperationException("当前会话没有可压缩的对话历史，或已有操作正在运行。");
        }

        _failedChatRun = null;
        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _activeOperationCancellationTokenSource = operationCancellation;
        try
        {
            return await CompressConversationCoreAsync(runner ?? _chatRunner, operationCancellation.Token, compressionRequest);
        }
        finally
        {
            _activeOperationCancellationTokenSource = null;
            UpdateOperationState(default);
        }
    }

    private async Task<bool> CompressConversationCoreAsync(ICodingChatRunner runner,
        CancellationToken cancellationToken, string? compressionRequest = null)
    {
        CopilotChatSession session = _chatManager.SelectedSession;
        AdvanceOperationState(CodingWorkTaskOperationState.Compressing);
        Exception? operationException = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await runner.TryCompactConversationAsync(session, compressionRequest, cancellationToken)) return false;
            await AppendRunNoticeAsync(session, new CopilotChatNotice(Lang.Current.Chat.Compression.Completed));
            return true;
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            operationException = exception;
            await AppendRunNoticeAsync(session, new CopilotChatNotice(Lang.Current.Chat.Compression.Cancelled));
            throw;
        }
        catch (Exception exception)
        {
            operationException = exception;
            await AppendRunNoticeAsync(session, new CopilotChatNotice(
                Lang.Format(Lang.Current.Chat.Compression.Failed, exception.Message), CopilotChatNoticeLevel.Error));
            session.Logger.LogDiagnostic("[CodingWorkTaskController][Compress]", $"SessionId={session.SessionId}", exception);
            throw;
        }
        finally
        {
            await FinishSessionAsync(session, operationException);
        }
    }

    public async Task StopActiveRunByUserAsync()
    {
        CancellationTokenSource? cancellation = _activeOperationCancellationTokenSource;
        CopilotChatSession session = _chatManager.SelectedSession;
        if (cancellation is null || cancellation.IsCancellationRequested) return;
        var state = _operationState;
        _userStoppedRunToken = cancellation.Token;
        await cancellation.CancelAsync();
        session.Logger.LogDiagnostic("[CodingWorkTaskController][Stop]",
            $"WorkTaskId={WorkTask?.Id}; SessionId={session.SessionId}; State={state}");
    }

    public void StopActiveRun()
    {
        _activeOperationCancellationTokenSource?.Cancel();
    }

    public Task<bool> StopLanguageServerAsync() => _codingAgent.StopLanguageServerAsync();

    private void ApplyWorkTaskMetadata(CopilotChatSession session)
    {
        if (WorkTask is not { } task) return;
        session.WorkTaskId = task.Id;
        session.WorkTaskName = task.Info.DisplayName;
    }

    private void AddOrUpdateSummary(CopilotChatSession session, bool insertAtTop)
    {
        CopilotChatSessionSummary? existing = Sessions.FirstOrDefault(item => item.SessionId == session.SessionId);
        var summary = new CopilotChatSessionSummary
        {
            SessionId = session.SessionId,
            Title = session.Title,
            WorkspacePath = session.WorkspacePath,
            WorkTaskId = session.WorkTaskId,
            WorkTaskName = session.WorkTaskName,
            StartedTime = session.StartedTime,
            MessageCount = session.ChatMessages.Count(message => !message.IsPresetInfo),
        };

        if (existing is not null)
        {
            int index = Sessions.IndexOf(existing);
            Sessions[index] = summary;
            if (insertAtTop && index > 0)
            {
                Sessions.Move(index, 0);
            }

            return;
        }

        if (insertAtTop)
        {
            Sessions.Insert(0, summary);
        }
        else
        {
            Sessions.Add(summary);
        }
    }

    private void EnsureCanChangeSession()
    {
        if (!CanChangeSession)
        {
            throw new InvalidOperationException("活动发送期间不能切换会话。");
        }
    }

    private bool HasActiveOperation => _operationState != CodingWorkTaskOperationState.Idle;

    private void AdvanceOperationState(CodingWorkTaskOperationState state)
    {
        UpdateOperationState(IsLoopActive ? state switch
        {
            CodingWorkTaskOperationState.Running => CodingWorkTaskOperationState.LoopRunning,
            CodingWorkTaskOperationState.Compressing => CodingWorkTaskOperationState.LoopCompressing,
            CodingWorkTaskOperationState.Finalizing => CodingWorkTaskOperationState.LoopFinalizing,
            _ => state,
        } : state);
    }

    /// <summary>请求停止并等待操作的 finally 和持久化收尾完成。</summary>
    public async Task StopAndWaitAsync()
    {
        Task completion = _operationCompletion?.Task ?? Task.CompletedTask;
        try { StopActiveRun(); }
        finally { await completion.ConfigureAwait(false); }
    }

    private void UpdateOperationState(CodingWorkTaskOperationState state)
    {
        if (_operationState == state) return;
        if (_operationState == CodingWorkTaskOperationState.Idle)
        {
            _operationCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        _operationState = state;
        if (state == CodingWorkTaskOperationState.Idle)
        {
            _activeRunner = null;
            _userStoppedRunToken = null;
            _operationCompletion?.TrySetResult();
            _operationCompletion = null;
        }
        OnStateChanged();
    }

    private void OnStateChanged()
    {
        foreach (var handler in Delegate.EnumerateInvocationList(StateChanged))
        {
            try { handler(this, EventArgs.Empty); }
            catch (Exception error)
            {
                _processLogger.LogDiagnostic("[CodingWorkTaskController][StateChanged]",
                    $"WorkTaskId={WorkTask?.Id}; State={_operationState}; Handler={handler.Method}", error);
            }
        }
    }
}