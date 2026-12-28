using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;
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
    private bool _changing;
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

    internal void SetInfo(WorkTaskInfo info) => _info = info;

    internal void NotifyInfoChanged() =>
        Application.NotifyObservers(InfoChanged, handler => handler(this, Info));

    internal void AcceptRuntime(WorkTaskInfo info, CodingWorkTaskRuntime runtime)
    {
        _info = info;
        runtime.InitializeTask(this);
        Runtime = runtime;
    }

    internal void DetachRuntime() => Runtime = null;

    internal CodingWorkTaskRuntime RequireRuntime() => Runtime ?? throw new InvalidOperationException($"Work task {Id} is not active.");

    internal WorkTaskInfo WithConfiguration(CodingWorkTaskRuntime runtime) => Info with
    {
        WorkspacePath = runtime.WorkspaceController.NextRunWorkspacePath,
        ModelReference = runtime.SelectedModelName,
        ReasoningEffort = runtime.RunOptions.ReasoningEffort,
    };

    internal CodingWorkTaskRuntime RequireStableRuntime()
    {
        if (_changing) throw new InvalidOperationException($"Work task {Id} is changing.");
        return RequireRuntime();
    }

    internal Task<WorkspaceChangeResult> ChangeWorkspaceAsync(string? path, CancellationToken cancellationToken) =>
        RequireStableRuntime().Controller.ChangeSessionWorkspaceAsync(path, cancellationToken);

    private Task _modelSave = Task.CompletedTask;
    private Task _effortSave = Task.CompletedTask;

    internal void SelectModel(string name)
    {
        if (Runtime?.SelectedModelName == name && (!_modelSave.IsCompleted || Info.ModelReference == name)) return;
        _modelSave = SaveSelectionAsync(SelectModelAsync(name));
    }

    internal void SetReasoningEffort(ReasoningEffort? effort)
    {
        if (Runtime?.RunOptions.ReasoningEffort == effort && (!_effortSave.IsCompleted || Info.ReasoningEffort == effort)) return;
        _effortSave = SaveSelectionAsync(SetReasoningEffortAsync(effort));
    }

    private async Task SaveSelectionAsync(Task save)
    {
        try { await save; }
        catch (Exception error)
        {
            await Application.ProcessLogger.TryLogDiagnosticAsync("[CodingAgentWorkTask][SaveSelection]",
                $"WorkTaskId={Id}; FilePath={Application.Paths.WorkTasksFile.FullName}", error);
            Application.ReportSaveFailure(error);
        }
    }

    internal async Task<bool> SelectModelAsync(string name)
    {
        var runtime = RequireStableRuntime();
        if (!runtime.SelectModel(name)) return false;
        await Application.UpdateAsync(this, info => info with { ModelReference = runtime.SelectedModelName });
        return true;
    }

    internal async Task SetReasoningEffortAsync(ReasoningEffort? effort)
    {
        var options = RequireStableRuntime().RunOptions;
        options.ReasoningEffort = effort;
        await Application.UpdateAsync(this, info => info with { ReasoningEffort = options.ReasoningEffort });
    }

    internal Task RenameAsync(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Application.UpdateAsync(this, info => info with { DisplayName = name.Trim() });
    }

    internal Task SaveAgentAsync(WorkTaskAgentInfo agent)
    {
        var snapshot = string.IsNullOrWhiteSpace(agent.Name) && string.IsNullOrWhiteSpace(agent.Description)
            && string.IsNullOrWhiteSpace(agent.SystemPrompt) ? null : agent with { };
        return Application.UpdateAsync(this, info => info with { WorkTaskAgent = snapshot });
    }

    internal async Task OpenAsync()
    {
        var runtime = await CodingWorkTaskRuntime.CreateAsync(Application);
        try
        {
            await runtime.RestoreConfigurationAsync(Info, validatePath: !Info.IsArchived);
            if (Info.IsArchived) await Application.RestoreAsync(this, runtime);
            else AcceptRuntime(Info, runtime);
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

    internal Task RestoreAsync()
    {
        if (!Info.IsArchived) throw new InvalidOperationException($"Work task {Id} is already active.");
        return ChangeRuntimeAsync(OpenAsync);
    }

    internal Task ArchiveAsync() => ChangeRuntimeAsync(() => Application.ArchiveAsync(this));

    internal Task ChangeRuntimeAsync(Func<Task> change) => Application.ChangeAsync(async () =>
    {
        if (_changing || Runtime?.IsWorking == true) throw new InvalidOperationException($"Work task {Id} is busy.");
        var previous = Runtime;
        _changing = true;
        try
        {
            await change();
            if (previous is not null && Runtime is null)
                await Application.ReleaseRemovedRuntimeAsync(this, previous);
            return true;
        }
        finally { _changing = false; }
    });

    internal async Task ReleaseAsync()
    {
        if (Runtime is not { } runtime) return;
        await Task.WhenAll(_modelSave, _effortSave);
        await runtime.DisposeAsync();
        Runtime = null;
    }

    private async Task<CodingWorkTaskRuntime> PrepareChatAsync()
    {
        var runtime = RequireStableRuntime();
        await runtime.RestorePendingSessionAsync();
        if (RequireStableRuntime() != runtime)
            throw new InvalidOperationException($"Work task {Id} changed during session restoration.");
        return runtime;
    }

    internal async Task<CopilotChatSession?> SubmitAsync(IReadOnlyList<AIContent> contents, CancellationToken cancellationToken,
        bool allowInterruption = true)
    {
        var runtime = await PrepareChatAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (!allowInterruption && runtime.IsWorking) throw new InvalidOperationException($"Work task {Id} is busy.");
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
        Application.InvokeAsync(async () =>
        {
            await SubmitAsync(contents, cancellationToken, allowInterruption: false);
            return true;
        }, cancellationToken);
}
