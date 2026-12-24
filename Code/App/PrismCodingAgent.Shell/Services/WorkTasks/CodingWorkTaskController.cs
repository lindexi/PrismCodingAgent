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
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.Workspace;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

/// <summary>
/// 表示工作任务的完整业务操作状态，统一驱动界面属性和命令可用性。
/// 循环状态在单轮完成后仍保持活动，只有最外层操作完成收尾并清理取消源后才进入空闲。
/// </summary>
internal enum CodingWorkTaskOperationState
{
    /// <summary>没有活动操作，可以发送、压缩或切换会话。</summary>
    Idle,

    /// <summary>单次运行正在执行，允许向活动运行提交插话。</summary>
    Running,

    /// <summary>正在执行手动压缩，尚未进入保存收尾。</summary>
    Compressing,

    /// <summary>单次运行或手动压缩正在保存及收尾，操作尚未结束。</summary>
    Finalizing,

    /// <summary>循环中的当前轮正在执行，允许插话；取消循环勾选不立即终止当前轮。</summary>
    LoopRunning,

    /// <summary>循环正在执行轮末压缩，仍属于同一个活动循环操作。</summary>
    LoopCompressing,

    /// <summary>循环正在保存当前轮或压缩结果，尚未决定进入下一轮或结束循环。</summary>
    LoopFinalizing,

    /// <summary>循环执行失败后等待重试，可通过停止取消等待。</summary>
    LoopWaitingToRetry,
}

internal sealed class CodingWorkTaskController
{
    private readonly CopilotChatManager _chatManager;
    private readonly ICodingChatSessionStore _sessionStore;
    private readonly ICodingChatRunner _chatRunner;
    private readonly CodingWorkspaceController _workspaceController;
    private readonly CodingAgent _codingAgent;
    private readonly TimeProvider _timeProvider;
    private readonly ISessionCopilotChatLogger? _processLogger;
    private readonly CodingChatSettingsService? _settingsService;
    private Guid? _workTaskId;
    private string? _workTaskName;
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

    internal WorkTaskAgent? WorkTaskAgent { get; set; }

    internal void SetWorkTask(Guid workTaskId, string workTaskName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workTaskName);
        _workTaskId = workTaskId;
        _workTaskName = workTaskName.Trim();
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
            await _workspaceController.ChangeWorkspaceAsync(session.WorkspacePath, cancellationToken);
        }
        catch
        {
            await TryAddSessionOperationNoticeAsync();
            throw;
        }

        await SelectSessionAsync(session);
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
            await _chatManager.SelectedSession.Logger.TryLogDiagnosticAsync("[CodingWorkTaskController][ResumeSession]",
                $"恢复会话失败，保留初始会话。WorkTaskId={_workTaskId} SessionId={sessionId}", exception);
            return;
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
        await _workspaceController.ChangeWorkspaceAsync(newSession.WorkspacePath, cancellationToken);
        await _sessionStore.SaveSessionAsync(newSession, cancellationToken);

        CopilotChatSession previousSession = _chatManager.SelectedSession;
        AddOrUpdateSummary(previousSession, insertAtTop: false);
        _chatManager.AddSession(newSession, select: true);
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
                await session.Logger.TryLogDiagnosticAsync("[CodingWorkTaskController][SaveAndUnloadSession]", "保存会话失败。", exception);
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
            await _chatManager.SelectedSession.Logger.TryLogDiagnosticAsync("[CodingWorkTaskController][SessionOperationNotice]", "添加会话通知失败。", exception);
        }
    }

    public async Task DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        EnsureCanChangeSession();
        CopilotChatSession? session = _chatManager.ChatSessions.FirstOrDefault(item => item.SessionId == sessionId);
        await _sessionStore.DeleteSessionAsync(sessionId, cancellationToken);
        _deletedSessionIds.Add(sessionId);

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

        ICodingChatRunner chatRunner = runner ?? _chatRunner;
        if (IsRunActive)
        {
            Guid sessionId = _chatManager.SelectedSession.SessionId;
            await _chatManager.ChatLogger.LogDiagnosticAsync
            (
                sessionId,
                "运行",
                $"开始提交插话。调用方取消={cancellationToken.IsCancellationRequested}。"
            );
            try
            {
                await chatRunner.InjectMessageAsync(runContents, cancellationToken);
                await _chatManager.ChatLogger.LogDiagnosticAsync(sessionId, "运行", "插话提交完成。");
            }
            catch (Exception exception)
            {
                await _chatManager.ChatLogger.LogDiagnosticAsync
                (
                    sessionId,
                    "运行",
                    $"插话提交失败。调用方取消={cancellationToken.IsCancellationRequested}。",
                    exception
                );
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
        UpdateOperationState(CodingWorkTaskOperationState.Running);
        try
        {
            await RunSingleMessageAsync
            (
                chatRunner,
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
        try
        {
            // 让发送先返回，标题模型的同步初始化也不占用发送收尾。
            await Task.Yield();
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
            await session.Logger.TryLogDiagnosticAsync("[CodingWorkTaskController][GenerateSessionTitle]", "生成会话标题失败。", exception);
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
        UpdateOperationState(CodingWorkTaskOperationState.Running);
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
        if (!HasActiveOperation)
        {
            // 在没有活动操作时，立即保存会话以确保通知持久化。
            await SaveSessionAsync(session);
        }
        else
        {
            // 还在聊天过程中，那就等聊天结束的时候统一保存就好了
        }
    }

    internal Task SaveSessionAsync(CopilotChatSession session) => _sessionStore.SaveSessionAsync(session, CancellationToken.None);

    private CodingToolContext CaptureToolContext(CodingChatRunOptions options) => new()
    {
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
        string? prompt = WorkTaskAgent?.SystemPrompt;
        if (continuation is null && !string.IsNullOrWhiteSpace(prompt) && CopilotChatManager.IsEmptySession(session))
        {
            runContents = [new TextContent(prompt + "\n\n"), .. runContents];
        }

        await _chatManager.ChatLogger.LogDiagnosticAsync
        (
            session.SessionId,
            "运行",
            $"运行开始。工作任务={session.WorkTaskName ?? "未设置"}；工作任务Id={session.WorkTaskId?.ToString() ?? "未设置"}；工作路径={session.WorkspacePath ?? "未设置"}；自动压缩={options.EnableAutomaticCompression}；dotnet run={options.EnableDotNetRun}；思考强度={options.ReasoningEffort?.ToString() ?? "默认"}；调用方取消={cancellationToken.IsCancellationRequested}；ProcessId={Environment.ProcessId}。"
        );
        Exception? runException = null;
        CopilotChatMessage? assistantMessage = continuation?.Assistant;
        try
        {
            ICodingAgentRunResult runResult = continuation is null
                ? await chatRunner.RunAsync(runContents, toolContext, cancellationToken)
                : await continuation.Runner.ContinueAsync(toolContext, continuation.Assistant, cancellationToken);
            assistantMessage = runResult.AssistantChatMessage;
            await runResult.CompletionTask;
            await _chatManager.ChatLogger.LogDiagnosticAsync(session.SessionId, "运行", "运行正常完成。");
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            runException = exception;
            var notice = new CopilotChatNotice(Lang.Current.Chat.Stopped);
            if (_userStoppedRunToken == cancellationToken)
            {
                RegisterChatContinuation(notice, toolContext, chatRunner, assistantMessage);
            }
            await session.AddEntryAsync(notice);
            await LogOperationFailureAsync(session, "运行", "运行已取消。", exception);
            throw;
        }
        catch (Exception exception)
        {
            runException = exception;
            var notice = new CopilotChatNotice(
                Localizations.Lang.Format(Lang.Current.Chat.RunFailed, exception.Message), CopilotChatNoticeLevel.Error);
            RegisterChatContinuation(notice, toolContext, chatRunner,
                (chatRunner as CodingAgentChatRunner)?.FailedAssistantMessage);
            await session.AddEntryAsync(notice);
            await LogOperationFailureAsync
            (
                session,
                "运行",
                $"运行异常结束。异常类型={exception.GetType().FullName}；运行令牌取消={cancellationToken.IsCancellationRequested}；活动取消源存在={_activeOperationCancellationTokenSource is not null}；活动取消源已取消={_activeOperationCancellationTokenSource?.IsCancellationRequested == true}；状态={_operationState}。",
                exception
            );
            throw;
        }
        finally
        {
            AdvanceOperationState(CodingWorkTaskOperationState.Finalizing);
            try
            {
                await _chatManager.ChatLogger.LogDiagnosticAsync(session.SessionId, "会话保存", "开始保存运行后的会话。");
                if (assistantMessage is not null)
                {
                    await _sessionStore.SaveSnapshotAsync(session, assistantMessage.SessionSnapshotId, CancellationToken.None);
                }
                await _sessionStore.SaveSessionAsync(session, CancellationToken.None);
                AddOrUpdateSummary(session, insertAtTop: true);
                await _chatManager.ChatLogger.LogDiagnosticAsync(session.SessionId, "会话保存", "运行后的会话保存完成。");
            }
            catch (Exception saveException) when (runException is not null)
            {
                runException.Data["SessionSaveException"] = saveException;
                await session.Logger.TryLogDiagnosticAsync("[CodingWorkTaskController][SaveSession]", "保存会话失败。", saveException);
            }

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
        UpdateOperationState(CodingWorkTaskOperationState.LoopRunning);
        try
        {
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
        UpdateOperationState(CodingWorkTaskOperationState.Compressing);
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
            await session.AddEntryAsync(new CopilotChatNotice(Lang.Current.Chat.Compression.Completed));
            return true;
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            operationException = exception;
            await session.AddEntryAsync(new CopilotChatNotice(Lang.Current.Chat.Compression.Cancelled));
            throw;
        }
        catch (Exception exception)
        {
            operationException = exception;
            await session.AddEntryAsync(new CopilotChatNotice(
                Localizations.Lang.Format(Lang.Current.Chat.Compression.Failed, exception.Message), CopilotChatNoticeLevel.Error));
            await LogOperationFailureAsync(session, "压缩", "压缩失败", exception);
            throw;
        }
        finally
        {
            AdvanceOperationState(CodingWorkTaskOperationState.Finalizing);
            try
            {
                await _sessionStore.SaveSessionAsync(session, CancellationToken.None);
                AddOrUpdateSummary(session, insertAtTop: true);
            }
            catch (Exception saveException) when (operationException is not null)
            {
                operationException.Data["SessionSaveException"] = saveException;
                await session.Logger.TryLogDiagnosticAsync("[CodingWorkTaskController][SaveSession]", "保存会话失败。", saveException);
            }
        }
    }

    private async Task LogOperationFailureAsync(CopilotChatSession session, string category,
        string message, Exception operationException)
    {
        try
        {
            await _chatManager.ChatLogger.LogDiagnosticAsync(session.SessionId, category, message, operationException);
        }
        catch (Exception logException)
        {
            operationException.Data["DiagnosticLogException"] = logException;
            await _processLogger.TryLogDiagnosticAsync("[CodingWorkTaskController][LogOperationFailure]",
                $"记录会话诊断失败。SessionId={session.SessionId} Category={category}", logException);
        }
    }

    public async Task StopActiveRunByUserAsync()
    {
        CancellationTokenSource? cancellation = _activeOperationCancellationTokenSource;
        CopilotChatSession session = _chatManager.SelectedSession;
        await _chatManager.ChatLogger.LogDiagnosticAsync
        (
            session.SessionId,
            "停止",
            $"用户请求停止运行。状态={_operationState}；循环活动={IsLoopActive}；活动取消源存在={_activeOperationCancellationTokenSource is not null}；活动取消源已取消={_activeOperationCancellationTokenSource?.IsCancellationRequested == true}。"
        );
        if (cancellation is null || !ReferenceEquals(cancellation, _activeOperationCancellationTokenSource)
            || cancellation.IsCancellationRequested)
        {
            return;
        }

        _userStoppedRunToken = cancellation.Token;
        cancellation.Cancel();
    }

    public void StopActiveRun()
    {
        _activeOperationCancellationTokenSource?.Cancel();
    }

    public Task<bool> StopLanguageServerAsync() => _codingAgent.StopLanguageServerAsync();

    private void ApplyWorkTaskMetadata(CopilotChatSession session)
    {
        if (_workTaskId is not Guid workTaskId || string.IsNullOrWhiteSpace(_workTaskName))
        {
            return;
        }

        session.WorkTaskId = workTaskId;
        session.WorkTaskName = _workTaskName;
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
        StopActiveRun();
        await completion.ConfigureAwait(false);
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
            _userStoppedRunToken = null;
        }
        try
        {
            OnStateChanged();
        }
        finally
        {
            if (state == CodingWorkTaskOperationState.Idle)
            {
                _operationCompletion?.TrySetResult();
            }
        }
    }

    private void OnStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
}