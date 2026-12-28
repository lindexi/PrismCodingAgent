using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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

/// <summary>在所属线程管理工作项目录和共享设置。</summary>
internal sealed class CodingAgentApplication : ICodingAgentApplication, IAsyncDisposable
{
    private readonly ObservableCollection<CodingAgentWorkTask> _tasks = [];
    private readonly WorkTaskStore _store;
    private volatile IReadOnlyList<ICodingAgentWorkTask> _snapshot = [];

    private CodingAgentApplication(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher)
    {
        Paths = paths;
        Dispatcher = dispatcher;
        FileLogger = new FileCopilotChatLogger(paths.LogDirectory);
        ProcessLogger = FileLogger.CreateSessionLogger($"Main_{Environment.ProcessId}");
        Settings = new CodingChatSettingsService(paths);
        _store = new WorkTaskStore(paths);
        History = new FileCopilotChatSessionStore(paths.SessionDirectory.FullName, paths.LogDirectory, ProcessLogger);
        _tasks.CollectionChanged += (_, _) => _snapshot = Array.AsReadOnly(_tasks.ToArray());
        WorkTasks = new(_tasks);
    }

    internal IMainThreadDispatcher Dispatcher { get; }
    internal FileCopilotChatLogger FileLogger { get; }
    internal ISessionCopilotChatLogger ProcessLogger { get; }
    internal CodingChatSettingsService Settings { get; }
    internal CodingChatRoomPaths Paths { get; }
    internal FileCopilotChatSessionStore History { get; }
    internal WorkTaskRecoveryInfo? RecoveryInfo => _store.LastRecoveryInfo;
    internal ReadOnlyObservableCollection<CodingAgentWorkTask> WorkTasks { get; }
    IReadOnlyList<ICodingAgentWorkTask> ICodingAgentApplication.WorkTasks => _snapshot;
    internal bool IsDisposed { get; private set; }
    internal IEnumerable<string> ModelNames => WorkTasks.Select(task => task.Runtime).OfType<CodingWorkTaskRuntime>()
        .SelectMany(runtime => runtime.EndpointManager.GetSupportedModels())
        .Select(CodingWorkTaskRuntime.GetModelName).Distinct(StringComparer.Ordinal);

    internal static async Task<CodingAgentApplication> OpenAsync(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher)
    {
        paths.EnsureDirectories();
        var app = new CodingAgentApplication(paths, dispatcher);
        var initial = await app.Settings.LoadAsync();
        if (initial.ModelConfigurationError is { } error)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        app.Settings.ApplyShellSettings(initial.ModelConfiguration ?? new(), initial.ShellSettings);
        var records = await app._store.LoadAsync();
        try
        {
            foreach (var info in records.OrderBy(info => info.IsArchived))
            {
                var task = new CodingAgentWorkTask(app, info);
                app._tasks.Add(task);
                if (!info.IsArchived) await task.OpenAsync();
            }
            if (!app.WorkTasks.Any(task => !task.Info.IsArchived)) await app.CreateWorkTaskAsync();
            return app;
        }
        catch
        {
            await app.ReleaseRuntimesAsync();
            throw;
        }
    }

    internal CodingAgentWorkTask? Find(Guid id) => WorkTasks.FirstOrDefault(task => task.Id == id);
    internal bool CanRemove(CodingAgentWorkTask task) => task.Info.IsArchived || WorkTasks.Any(other => other != task && !other.Info.IsArchived);

    internal async Task<CodingAgentWorkTask> CreateWorkTaskAsync(string? displayName = null)
    {
        if (displayName is not null) ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        var task = new CodingAgentWorkTask(this, new WorkTaskInfo
        {
            Id = Guid.NewGuid(),
            DisplayName = displayName?.Trim() ?? $"{Lang.Current.WorkTask.Title} {WorkTasks.Count(item => !item.Info.IsArchived) + 1}",
        });
        await task.OpenAsync();
        _tasks.Insert(0, task);
        await SaveWorkTasksAsync(task.Id);
        return task;
    }

    internal async Task MoveToTopAsync(CodingAgentWorkTask task)
    {
        if (task.Info.IsArchived) throw new InvalidOperationException($"Cannot move work task {task.Id} to top: the task is archived.");
        int index = _tasks.IndexOf(task);
        if (index == 0) return;
        _tasks.Move(index, 0);
        await SaveWorkTasksAsync(task.Id);
    }

    internal void MoveAfterArchiveChange(CodingAgentWorkTask task)
    {
        _tasks.Move(_tasks.IndexOf(task), task.Info.IsArchived ? _tasks.Count - 1 : 0);
    }

    internal async Task DeleteAsync(CodingAgentWorkTask task)
    {
        task.EnsureRemovable("delete");
        var runtime = task.DetachRuntime();
        try
        {
            _tasks.Remove(task);
            await SaveWorkTasksAsync(task.Id);
        }
        finally
        {
            if (runtime is not null) await task.ReleaseRuntimeAsync(runtime);
        }
    }

    internal async Task SaveWorkTasksAsync(Guid? workTaskId = null, [System.Runtime.CompilerServices.CallerMemberName] string operation = "")
    {
        try { await _store.SaveAsync(WorkTasks.Select(task => task.EffectiveInfo).ToArray()); }
        catch (Exception error)
        {
            await ProcessLogger.TryLogDiagnosticAsync("[CodingAgentApplication][SaveWorkTasks]",
                $"Operation={operation}; WorkTaskId={workTaskId}; FilePath={Paths.WorkTasksFile.FullName}", error);
            throw new IOException(Lang.Format(Lang.Current.WorkTask.SaveFailed, error.Message), error);
        }
    }

    internal async Task SaveSettingsAsync(AgentApiManagerConfiguration configuration, PrismCodingAgentShellSettings settings,
        CancellationToken cancellationToken = default)
    {
        await Settings.SaveAsync(configuration, settings, cancellationToken);
        var applied = new List<CodingAgentWorkTask>();
        var failures = new List<Exception>();
        foreach (var task in WorkTasks)
        {
            if (task.Runtime is not { } runtime) continue;
            try
            {
                runtime.ApplyModelConfiguration(configuration);
                task.UpdateConfiguration();
                applied.Add(task);
            }
            catch (Exception error)
            {
                failures.Add(new InvalidOperationException($"Settings saved but could not be applied to work task {task.Id}.", error));
            }
        }
        try { await SaveWorkTasksAsync(); }
        catch (IOException error) { failures.Add(error); }
        foreach (var task in applied)
        {
            task.NotifyInfoChanged();
            task.Runtime?.NotifyModelsChanged();
        }
        if (failures.Count > 0) throw new AggregateException("Settings saved, but some work task updates failed.", failures);
    }

    internal Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        Task<T> Execute()
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return action();
        }
        return Dispatcher.CheckAccess() ? Execute() : Dispatcher.InvokeAsync(Execute);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        try
        {
            foreach (var task in WorkTasks)
            {
                if (task.Runtime is not { } runtime) continue;
                try { runtime.Controller.StopActiveRun(); }
                catch (Exception error)
                {
                    await ProcessLogger.TryLogDiagnosticAsync("[CodingAgentApplication][Stop]", $"WorkTaskId={task.Id}", error);
                }
                task.RememberLastSession();
            }
            await SaveWorkTasksAsync();
        }
        catch (IOException error)
        {
            System.Diagnostics.Trace.TraceError("[CodingAgentApplication][Shutdown] FilePath={0}; {1}", Paths.WorkTasksFile.FullName, error);
        }
        finally { await ReleaseRuntimesAsync(); }
    }

    private Task ReleaseRuntimesAsync() => Task.WhenAll(WorkTasks.Select(task => task.ReleaseAsync()));
}
