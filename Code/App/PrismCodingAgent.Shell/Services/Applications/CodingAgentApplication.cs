using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Coding.Applications;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Logging;
using AgentLib.Logging.Sessions;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.CodingShell.Services.Applications;

/// <summary>拥有工作任务及共享配置。目录快照中的工作项在归档和恢复期间保持身份。</summary>
internal sealed class CodingAgentApplication : ICodingAgentApplication, IAsyncDisposable
{
    private readonly SemaphoreSlim _commit = new(1, 1);
    private readonly WorkTaskStore _store;
    private readonly IMainThreadDispatcher _dispatcher;
    private readonly Func<CodingChatSettingsService, Task<CodingWorkTaskRuntime>> _createRuntime;
    private volatile IReadOnlyList<CodingAgentWorkTask> _tasks = [];
    private readonly HashSet<Task> _changes = [];
    private readonly List<CodingWorkTaskRuntime> _failedCleanup = [];
    private Task? _shutdown;
    private bool _closing;

    private CodingAgentApplication(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher,
        Func<CodingChatSettingsService, Task<CodingWorkTaskRuntime>> createRuntime, ISessionCopilotChatLogger? processLogger)
    {
        Paths = paths;
        _dispatcher = dispatcher;
        _createRuntime = createRuntime;
        Settings = new CodingChatSettingsService(paths);
        _store = new WorkTaskStore(paths);
        History = new FileCopilotChatSessionStore(paths.SessionDirectory.FullName, paths.LogDirectory, processLogger);
    }

    internal CodingChatSettingsService Settings { get; }
    internal CodingChatRoomPaths Paths { get; }
    internal FileCopilotChatSessionStore History { get; }
    internal WorkTaskRecoveryInfo? RecoveryInfo => _store.LastRecoveryInfo;
    internal IReadOnlyList<CodingAgentWorkTask> WorkTasks => _tasks;
    IReadOnlyList<ICodingAgentWorkTask> ICodingAgentApplication.WorkTasks => _tasks;
    internal event NotifyCollectionChangedEventHandler? CollectionChanged;
    internal event Action<Exception>? ConfigurationSaveFailed;
    internal event Action<Exception>? ObserverFailed;
    internal IEnumerable<string> ModelNames => WorkTasks.Select(task => task.Runtime).OfType<CodingWorkTaskRuntime>()
        .SelectMany(runtime => runtime.EndpointManager.GetSupportedModels())
        .Select(CodingWorkTaskRuntime.GetModelName).Distinct(StringComparer.Ordinal);

    internal static Task<CodingAgentApplication> OpenAsync(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher,
        FileCopilotChatLogger? fileLogger = null, ISessionCopilotChatLogger? processLogger = null) =>
        OpenAsync(paths, dispatcher, settings => CodingWorkTaskRuntime.CreateAsync(paths, dispatcher,
            fileLogger ??= new FileCopilotChatLogger(paths.LogDirectory), processLogger, settings), processLogger);

    internal static async Task<CodingAgentApplication> OpenAsync(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher,
        Func<CodingChatSettingsService, Task<CodingWorkTaskRuntime>> createRuntime, ISessionCopilotChatLogger? processLogger = null)
    {
        paths.EnsureDirectories();
        var app = new CodingAgentApplication(paths, dispatcher, createRuntime, processLogger);
        var initial = await app.Settings.LoadAsync();
        if (initial.ModelConfigurationError is not null) throw new System.Text.Json.JsonException(initial.ModelConfigurationError);
        app.Settings.ApplyShellSettings(initial.ModelConfiguration ?? new(), initial.ShellSettings);
        var records = await app._store.LoadAsync();
        app._tasks = Array.AsReadOnly(records.OrderBy(info => info.IsArchived)
            .Select(info => new CodingAgentWorkTask(app, info)).ToArray());
        try
        {
            foreach (var task in app.WorkTasks.Where(task => !task.Info.IsArchived))
                await task.OpenAsync();
            if (!app.WorkTasks.Any(task => !task.Info.IsArchived)) await app.CreateWorkTaskAsync();
            return app;
        }
        catch (Exception startupError)
        {
            try { await app.ReleaseRuntimesAsync(); }
            catch (Exception cleanupError) { throw new AggregateException(startupError, cleanupError); }
            throw;
        }
    }

    internal Task<CodingWorkTaskRuntime> CreateRuntimeAsync() =>
        _createRuntime(Settings);

    internal CodingAgentWorkTask? Find(Guid id) => WorkTasks.FirstOrDefault(task => task.Id == id);
    internal bool CanRemove(CodingAgentWorkTask task) => task.Info.IsArchived || WorkTasks.Any(other => other != task && !other.Info.IsArchived);

    // 退出时既要等待提交，也要等待提交前的资源准备和提交后的释放。
    internal async Task<T> ChangeAsync<T>(Func<Task<T>> operation)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_changes)
        {
            ObjectDisposedException.ThrowIf(_closing, this);
            _changes.Add(completion.Task);
        }
        try { return await operation(); }
        finally
        {
            lock (_changes) _changes.Remove(completion.Task);
            completion.SetResult();
        }
    }

    internal Task<CodingAgentWorkTask> CreateWorkTaskAsync(string? displayName = null) => ChangeAsync(async () =>
    {
        if (displayName is not null) ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var runtime = await CreateRuntimeAsync();
        var task = new CodingAgentWorkTask(this, new WorkTaskInfo
        {
            Id = Guid.NewGuid(),
            DisplayName = displayName?.Trim() ?? $"{Lang.Current.WorkTask.Title} {WorkTasks.Count(item => !item.Info.IsArchived) + 1}",
        });
        try
        {
            await CommitAsync(async () =>
            {
                task.AcceptRuntime(task.WithConfiguration(runtime), runtime);
                var next = WorkTasks.Prepend(task).ToArray();
                await SaveAsync(next.Select(item => item.Info));
                _tasks = Array.AsReadOnly(next);
                return () => Notify(new(NotifyCollectionChangedAction.Add, task, 0));
            });
            return task;
        }
        catch (Exception failure)
        {
            try { await runtime.DisposeAsync(); }
            catch (Exception cleanup) { throw new AggregateException(failure, cleanup); }
            throw;
        }
    });

    internal Task MoveToTopAsync(CodingAgentWorkTask task) => ChangeAsync(async () =>
    {
        await CommitAsync(() =>
        {
            if (task.Info.IsArchived) throw new InvalidOperationException($"Cannot move work task {task.Id} to top: the task is archived.");
            return MoveAsync(task, 0, task.Info, task.RequireRuntime());
        });
        return task;
    });

    internal Task DeleteAsync(CodingAgentWorkTask task) => task.ChangeRuntimeAsync(() => CommitAsync(async () =>
    {
        int index = GetRemovableIndex(task, "delete");
        var next = WorkTasks.Where(item => item != task).ToArray();
        await SaveAsync(next.Select(item => item.Info));
        task.DetachRuntime();
        _tasks = Array.AsReadOnly(next);
        return () => Notify(new(NotifyCollectionChangedAction.Remove, task, index));
    }));

    internal Task ArchiveAsync(CodingAgentWorkTask task) => CommitAsync(() =>
    {
        var runtime = task.RequireRuntime();
        var archived = task.WithConfiguration(runtime) with { IsArchived = true, LastSessionId = runtime.LastSessionId };
        return MoveAsync(task, WorkTasks.Count - 1, archived, null);
    });

    internal Task RestoreAsync(CodingAgentWorkTask task, CodingWorkTaskRuntime runtime) => CommitAsync(() =>
        MoveAsync(task, 0, task.WithConfiguration(runtime) with { IsArchived = false }, runtime));

    private async Task<Action?> MoveAsync(CodingAgentWorkTask task, int destination, WorkTaskInfo info, CodingWorkTaskRuntime? runtime)
    {
        int index = info.IsArchived ? GetRemovableIndex(task, "archive") : IndexOf(task);
        bool changed = info != task.Info;
        if (!changed && destination == index) return null;
        var next = WorkTasks.ToList();
        next.RemoveAt(index);
        next.Insert(destination, task);
        await SaveAsync(next.Select(item => item == task ? info : item.Info));
        if (runtime is null)
        {
            task.DetachRuntime();
            task.SetInfo(info);
        }
        else if (task.Runtime != runtime) task.AcceptRuntime(info, runtime);
        _tasks = next.AsReadOnly();
        return () =>
        {
            Notify(new(NotifyCollectionChangedAction.Move, task, destination, index));
            if (changed) task.NotifyInfoChanged();
        };
    }

    private int GetRemovableIndex(CodingAgentWorkTask task, string operation)
    {
        int index = IndexOf(task);
        if (!CanRemove(task))
            throw new InvalidOperationException($"Cannot {operation} work task {task.Id}: it is the last active task.");
        return index;
    }

    internal Task UpdateAsync(CodingAgentWorkTask task, Func<WorkTaskInfo, WorkTaskInfo> update) => ChangeAsync(async () =>
    {
        await CommitAsync(async () =>
        {
            IndexOf(task);
            var next = update(task.Info);
            if (next == task.Info) return null;
            await SaveAsync(WorkTasks.Select(item => item == task ? next : item.Info));
            task.SetInfo(next);
            return task.NotifyInfoChanged;
        });
        return task;
    });

    // 在所属线程发布完整状态，释放提交锁后再同步通知观察者。
    private async Task CommitAsync(Func<Task<Action?>> commit)
    {
        await _commit.WaitAsync();
        Action? notify;
        try { notify = await commit(); }
        finally { _commit.Release(); }
        notify?.Invoke();
    }

    private int IndexOf(CodingAgentWorkTask task)
    {
        var tasks = WorkTasks;
        for (int i = 0; i < tasks.Count; i++) if (tasks[i] == task) return i;
        throw new InvalidOperationException($"Work task {task.Id} is no longer in the application.");
    }

    private Task SaveAsync(IEnumerable<WorkTaskInfo> records) => _store.SaveAsync(records.ToArray());

    private void Notify(NotifyCollectionChangedEventArgs change) =>
        NotifyObservers(CollectionChanged, handler => handler(this, change));

    internal void NotifyObservers<T>(T? observers, Action<T> invoke) where T : Delegate =>
        Dispatch(observers, invoke, error => Dispatch(ObserverFailed, report => report(error)));

    private static void Dispatch<T>(T? observers, Action<T> invoke, Action<Exception>? reportFailure = null) where T : Delegate
    {
        foreach (var handler in Delegate.EnumerateInvocationList(observers))
        {
            try { invoke(handler); }
            catch (Exception error)
            {
                System.Diagnostics.Trace.TraceError("[CodingAgentApplication][Notify] Observer={0}; {1}", handler.Method, error);
                reportFailure?.Invoke(error);
            }
        }
    }

    internal void ReportSaveFailure(Exception error)
    {
        System.Diagnostics.Trace.TraceError("[CodingAgentApplication][Save] FilePath={0}; {1}", Paths.WorkTasksFile.FullName, error);
        Dispatch(ConfigurationSaveFailed, report => report(error));
    }

    internal Task SaveSettingsAsync(AgentApiManagerConfiguration configuration, PrismCodingAgentShellSettings settings,
        CancellationToken cancellationToken = default) => ChangeAsync(async () =>
    {
        var applied = new List<CodingWorkTaskRuntime>();
        var failures = new List<Exception>();
        try
        {
            await CommitAsync(async () =>
            {
                await Settings.SaveAsync(configuration, settings, cancellationToken);
                var changed = new Dictionary<CodingAgentWorkTask, WorkTaskInfo>();
                foreach (var task in WorkTasks)
                {
                    if (task.Runtime is not { } runtime) continue;
                    try
                    {
                        runtime.ApplyModelConfiguration(configuration);
                        applied.Add(runtime);
                    }
                    catch (Exception error) when (error is InvalidOperationException or ArgumentException or FormatException)
                    {
                        failures.Add(new InvalidOperationException($"Settings saved but could not be applied to work task {task.Id}.", error));
                        continue;
                    }
                    var name = runtime.SelectedModelName;
                    if (name != task.Info.ModelReference) changed.Add(task, task.Info with { ModelReference = name });
                }
                if (changed.Count == 0) return null;
                await SaveAsync(WorkTasks.Select(task => changed.GetValueOrDefault(task, task.Info)));
                foreach (var (task, info) in changed) task.SetInfo(info);
                return () =>
                {
                    foreach (var task in changed.Keys) task.NotifyInfoChanged();
                };
            });
        }
        finally
        {
            // 全局配置已生效时，即使任务目录写入失败，界面也要展示实际可用模型。
            foreach (var runtime in applied) runtime.NotifyModelsChanged();
        }
        if (failures.Count > 0)
        {
            var errors = new AggregateException(failures);
            throw new InvalidOperationException(errors.Message, errors);
        }
        return true;
    });

    internal Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        Task<T> Execute()
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_closing, this);
            return action();
        }
        return _dispatcher.CheckAccess() ? Execute() : _dispatcher.InvokeAsync(Execute);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        lock (_changes)
        {
            _closing = true;
            if (_shutdown is null || _shutdown.IsFaulted) _shutdown = CloseAsync(Task.WhenAll(_changes));
            return new ValueTask(_shutdown);
        }
    }

    private async Task CloseAsync(Task pending)
    {
        await pending;
        try
        {
            var records = WorkTasks.Select(task => task.Runtime is { } runtime
                ? task.Info with { LastSessionId = runtime.LastSessionId } : task.Info).ToArray();
            if (!records.SequenceEqual(WorkTasks.Select(task => task.Info))) await SaveAsync(records);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ReportSaveFailure(error);
        }
        finally { await ReleaseRuntimesAsync(); }
    }

    internal async Task ReleaseRemovedRuntimeAsync(CodingAgentWorkTask task, CodingWorkTaskRuntime runtime)
    {
        try { await runtime.DisposeAsync(); }
        catch (Exception error)
        {
            _failedCleanup.Add(runtime);
            throw new InvalidOperationException($"Work task {task.Id} was saved, but its runtime could not be released.", error);
        }
    }

    private Task ReleaseRuntimesAsync() => Task.WhenAll(WorkTasks.Select(task => task.ReleaseAsync())
        .Concat(_failedCleanup.Select(runtime => runtime.DisposeAsync().AsTask())));
}
