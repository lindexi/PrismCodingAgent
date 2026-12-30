using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Exceptions;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Applications;
using PrismCodingAgent.CodingShell.Services.Workspace;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

/// <summary>工作项在归档前后保持身份，仅在活动期持有运行资源。</summary>
internal sealed class CodingAgentWorkTask(CodingAgentApplication application, WorkTaskInfo initialInfo)
    : ICodingAgentWorkTask
{
    private volatile WorkTaskInfo _info = initialInfo;
    private bool _restoring;
    internal CodingAgentApplication Application { get; } = application;
    internal CodingWorkTaskRuntime? Runtime { get; private set; }
    internal WorkTaskInfo Info => _info;
    internal Guid Id => Info.Id;
    internal event EventHandler<WorkTaskInfo>? InfoChanged;

    WorkTaskInfo ICodingAgentWorkTask.Info
    {
        get
        {
            var info = Info;
            return info.WorkTaskAgent is { } agent ? info with { WorkTaskAgent = agent with { } } : info;
        }
    }

    internal void UpdateConfiguration() => _info = EffectiveInfo;

    internal void RememberLastSession()
    {
        if (Runtime is not { } runtime) return;
        var session = runtime.ChatManager.SelectedSession;
        // 尚未恢复上次会话时，不能用默认空会话覆盖原记录。
        if (session.SessionId != runtime.LastSessionId) return;

        _info = Info with { LastSessionId = CopilotChatManager.IsEmptySession(session) ? null : session.SessionId };
    }

    internal void NotifyInfoChanged() => InfoChanged?.Invoke(this, Info);

    private async Task SaveInfoAsync(WorkTaskInfo info, [System.Runtime.CompilerServices.CallerMemberName] string operation = "")
    {
        _info = info;
        try { NotifyInfoChanged(); }
        finally { await Application.SaveWorkTasksAsync(Id, operation); }
    }

    internal void AcceptRuntime(WorkTaskInfo info, CodingWorkTaskRuntime runtime)
    {
        _info = info;
        runtime.InitializeTask(this);
        Runtime = runtime;
    }

    internal CodingWorkTaskRuntime? DetachRuntime()
    {
        var runtime = Runtime;
        Runtime = null;
        return runtime;
    }

    internal CodingWorkTaskRuntime RequireRuntime() => Runtime ?? throw new InvalidOperationException($"Work task {Id} is not active.");

    internal WorkTaskInfo WithConfiguration(CodingWorkTaskRuntime runtime) => Info with
    {
        WorkspacePath = runtime.WorkspaceController.NextRunWorkspacePath,
        ModelReference = runtime.SelectedModelName,
        ReasoningEffort = runtime.RunOptions.ReasoningEffort,
    };

    internal Task<WorkspaceChangeResult> ChangeWorkspaceAsync(string? path, CancellationToken cancellationToken) =>
        RequireRuntime().Controller.ChangeSessionWorkspaceAsync(path, cancellationToken);

    internal Task SaveConfigurationAsync() => SaveInfoAsync(EffectiveInfo);

    internal async Task<bool> SelectModelAsync(string name)
    {
        var runtime = RequireRuntime();
        if (runtime.SelectedModelName == name) return true;
        if (!runtime.TrySelectModel(name)) return false;
        try { runtime.NotifyModelsChanged(); }
        finally { await SaveInfoAsync(EffectiveInfo); }
        return true;
    }

    internal async Task SetReasoningEffortAsync(ReasoningEffort? effort)
    {
        var options = RequireRuntime().RunOptions;
        if (options.ReasoningEffort == effort) return;
        try { options.ReasoningEffort = effort; }
        finally { await SaveInfoAsync(EffectiveInfo); }
    }

    internal Task RenameAsync(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return SaveInfoAsync(Info with { DisplayName = name.Trim() });
    }

    internal Task SaveAgentAsync(WorkTaskAgentInfo agent)
    {
        var snapshot = string.IsNullOrWhiteSpace(agent.Name) && string.IsNullOrWhiteSpace(agent.Description)
            && string.IsNullOrWhiteSpace(agent.SystemPrompt) ? null : agent with { };
        return SaveInfoAsync(Info with { WorkTaskAgent = snapshot });
    }

    internal async Task OpenAsync()
    {
        var runtime = await CodingWorkTaskRuntime.CreateAsync(Application);
        try
        {
            await runtime.RestoreConfigurationAsync(Info, validatePath: !Info.IsArchived);
            ObjectDisposedException.ThrowIf(Application.IsDisposed, Application);
            AcceptRuntime(WithConfiguration(runtime) with { IsArchived = false }, runtime);
        }
        catch (Exception failure)
        {
            if (Runtime != runtime)
            {
                try { await runtime.DisposeAsync(); }
                catch (Exception cleanup) { throw new AggregateException(failure, cleanup); }
            }
            throw;
        }
    }

    internal async Task RestoreAsync()
    {
        if (!Info.IsArchived || _restoring) throw new WorkTaskStateException($"Work task {Id} is active or being restored.");
        _restoring = true;
        try { await OpenAsync(); }
        finally { _restoring = false; }
        await Application.MoveAfterArchiveChangeAsync(this);
    }

    internal void EnsureRemovable(string operation)
    {
        if (_restoring || Runtime?.IsWorking == true) throw new WorkTaskStateException($"Work task {Id} is busy.");
        if (!Application.CanRemove(this))
            throw new WorkTaskStateException($"Cannot {operation} work task {Id}: it is the last active task.");
    }

    internal async Task ArchiveAsync()
    {
        EnsureRemovable("archive");
        var runtime = RequireRuntime();
        RememberLastSession();
        _info = WithConfiguration(runtime) with { IsArchived = true };
        Runtime = null;
        try { await Application.MoveAfterArchiveChangeAsync(this); }
        finally { await ReleaseRuntimeAsync(runtime); }
    }

    internal Task ReleaseAsync() => DetachRuntime() is { } runtime ? ReleaseRuntimeAsync(runtime) : Task.CompletedTask;

    internal async Task ReleaseRuntimeAsync(CodingWorkTaskRuntime runtime)
    {
        try { await runtime.DisposeAsync(); }
        catch (Exception error)
        {
            Application.ProcessLogger.LogDiagnostic("[CodingAgentWorkTask][Release]", $"WorkTaskId={Id}", error);
        }
    }

    private async Task<CodingWorkTaskRuntime> PrepareChatAsync()
    {
        var runtime = RequireRuntime();
        await runtime.RestorePendingSessionAsync();
        if (Runtime != runtime)
            throw new InvalidOperationException($"Work task {Id} changed during session restoration.");
        return runtime;
    }

    internal async Task<CopilotChatSession?> SubmitAsync(IReadOnlyList<AIContent> contents, CancellationToken cancellationToken)
    {
        var runtime = await PrepareChatAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (!runtime.Controller.CanSend)
            throw new WorkTaskStateException($"Work task {Id} is busy.");
        // 只有新轮次返回用于生成标题的会话，插话由控制器交给正在运行的执行器。
        var session = runtime.Controller.IsRunActive ? null : runtime.ChatManager.SelectedSession;
        if (session is not null) runtime.RunOptions.LanguageTag = Lang.Current.IetfLanguageTag;
        await runtime.Controller.SendMessageAsync(contents, runtime.RunOptions,
            session is null ? null : runtime.Runner, cancellationToken);
        return session;
    }

    internal async Task RunLoopAsync(string prompt, CodingLoopOptions options)
    {
        var runtime = await PrepareChatAsync();
        runtime.RunOptions.LanguageTag = Lang.Current.IetfLanguageTag;
        await runtime.Controller.RunLoopIterationAsync(prompt, runtime.RunOptions, options, runtime.Runner);
    }

    internal async Task<bool> CompressAsync(string? request)
    {
        var runtime = await PrepareChatAsync();
        return await runtime.Controller.CompressConversationAsync(request, runtime.Runner);
    }

    internal async Task<(Guid SessionId, IReadOnlyList<CopilotChatMessage> Messages)> GetCurrentMessagesAsync(CancellationToken cancellationToken)
    {
        var runtime = await PrepareChatAsync();
        var id = runtime.Controller.SelectedSessionId;
        return (id, await GetMessagesAsync(id, cancellationToken));
    }

    internal WorkTaskState? State => Runtime is { } runtime
        ? new WorkTaskState(runtime.LastSessionId, runtime.Controller.OperationState) : null;

    internal WorkTaskInfo EffectiveInfo => Runtime is { } runtime ? WithConfiguration(runtime) : Info;

    /// <inheritdoc />
    public Task<WorkTaskState?> GetStateAsync(CancellationToken cancellationToken = default) =>
        Application.InvokeAsync(() => Task.FromResult(State), cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CopilotChatSessionSummary>> GetSessionsAsync(CancellationToken cancellationToken = default)
    {
        var summaries = await Application.History.ListSessionsAsync(cancellationToken).ConfigureAwait(false);
        var result = summaries.Where(item => item.WorkTaskId == Id).ToList();
        var current = await Application.InvokeAsync(() =>
        {
            var runtime = Runtime;
            var session = runtime?.ChatManager.SelectedSession;
            return Task.FromResult(session is null || session.SessionId != runtime?.LastSessionId ? null : new CopilotChatSessionSummary
            {
                SessionId = session.SessionId, WorkTaskId = Id, WorkTaskName = session.WorkTaskName,
                Title = session.Title, WorkspacePath = session.WorkspacePath, StartedTime = session.StartedTime,
                MessageCount = session.ChatMessages.Count(message => !message.IsPresetInfo),
            });
        }, cancellationToken).ConfigureAwait(false);
        if (current is not null)
        {
            result.RemoveAll(item => item.SessionId == current.SessionId);
            result.Insert(0, current);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CopilotChatMessage>> GetMessagesAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var current = await Application.InvokeAsync(() =>
        {
            var session = Runtime?.ChatManager.SelectedSession;
            return Task.FromResult(session?.SessionId == sessionId ? Snapshot(session.Entries) : null);
        }, cancellationToken).ConfigureAwait(false);
        if (current is not null) return current;
        var stored = await Application.History.LoadSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
        if (stored.WorkTaskId != Id)
            throw new InvalidOperationException($"Session {sessionId} does not belong to work task {Id}.");
        return stored.Entries.OfType<CopilotChatMessage>().ToArray();
    }

    private static CopilotChatMessage[] Snapshot(IEnumerable<CopilotChatEntry> entries) => entries.OfType<CopilotChatMessage>()
        .Select(message => message.Clone()).ToArray();

    /// <inheritdoc />
    public Task SendMessageAsync(IReadOnlyList<AIContent> contents, CancellationToken cancellationToken = default) =>
        Application.InvokeAsync(() => SubmitAsync(contents, cancellationToken), cancellationToken);
}
