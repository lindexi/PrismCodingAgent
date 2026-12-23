using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Logging;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Infrastructure;

internal static class ShellStartup
{
    internal static async Task<MainViewModel> InitializeAsync(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher,
        FileCopilotChatLogger? fileLogger = null, ISessionCopilotChatLogger? processLogger = null)
    {
        var runtimes = new List<CodingWorkTaskRuntime>();
        var tasks = new List<WorkTaskItemViewModel>();
        MainViewModel? mainViewModel = null;
        try
        {
            paths.EnsureDirectories();
            fileLogger ??= new FileCopilotChatLogger(paths.LogDirectory);
            await processLogger.TryLogDiagnosticAsync("[App][Startup]", $"Main ProcessId={Environment.ProcessId}");
            var languageSettingsService = new Services.Settings.CodingChatSettingsService(paths);
            var shellSettings = await languageSettingsService.LoadInitialShellSettingsAsync().ConfigureAwait(true);
            Lang.SwitchLanguage(ShellLanguage.Normalize(shellSettings.LanguageTag));
            await DefaultAbilityInstaller.InstallOnceAsync(paths.AbilitiesDirectory).ConfigureAwait(true);
            var abilityCatalog = new AbilityCatalog(paths.AbilitiesDirectory, processLogger);
            await abilityCatalog.RefreshAsync().ConfigureAwait(true);
            var workTaskStore = new WorkTaskStore(paths);
            IReadOnlyList<WorkTaskRecord> records = await workTaskStore.LoadAsync().ConfigureAwait(true);
            var workTaskManager = new WorkTaskManager(records, workTaskStore);
            WorkTaskRecord[] activeRecords = workTaskManager.Records.Where(record => !record.IsArchived).ToArray();

            if (activeRecords.Length == 0)
            {
                CodingWorkTaskRuntime runtime = await CodingWorkTaskRuntimeFactory
                    .InitializeAsync(paths, dispatcher, fileLogger, processLogger).ConfigureAwait(true);
                runtimes.Add(runtime);
                WorkTaskRecord record = await workTaskManager.CreateAsync($"{Lang.Current.WorkTask.Title} 1",
                    null, runtime.PrimaryModel is null ? null : runtime.ModelDisplayName, null).ConfigureAwait(true);
                tasks.Add(MainViewModel.CreateRuntimeTask(runtime, record, abilityCatalog));
            }
            else
            {
                foreach (WorkTaskRecord record in activeRecords)
                {
                    CodingWorkTaskRuntime runtime = await CodingWorkTaskRuntimeFactory
                        .InitializeAsync(paths, dispatcher, fileLogger, processLogger).ConfigureAwait(true);
                    runtimes.Add(runtime);
                    WorkTaskItemViewModel task = MainViewModel.CreateRuntimeTask(runtime, record, abilityCatalog);
                    tasks.Add(task);
                    await MainViewModel.RestoreTaskConfigurationAsync(task.Chat, runtime, record, validatePath: true)
                        .ConfigureAwait(true);
                }
            }

            await tasks[0].RestorePendingSessionAsync();
            mainViewModel = MainViewModel.Create(tasks, workTaskManager, runtimes[0].SettingsService,
                () => CodingWorkTaskRuntimeFactory.InitializeAsync(paths, dispatcher, fileLogger, processLogger),
                abilityCatalog, paths, FormatWorkTaskRecoveryMessage(workTaskStore.LastRecoveryInfo));
            await mainViewModel.InitializeSettingsAsync().ConfigureAwait(true);
            return mainViewModel;
        }
        catch
        {
            try
            {
                await DisposeStartupStateAsync(mainViewModel, tasks, runtimes).ConfigureAwait(true);
            }
            catch (Exception cleanupError)
            {
                await processLogger.TryLogDiagnosticAsync("[App][Startup]", "启动失败后释放资源失败。", cleanupError);
            }

            throw;
        }
    }

    internal static async Task StartMcpAsync(MainViewModel shell, IMainThreadDispatcher dispatcher,
        ISessionCopilotChatLogger? logger)
    {
        var host = new ShellMcpHost(shell, dispatcher, logger);
        try
        {
            McpConnectionInfo connection = await host.StartAsync();
            if (shell.SettingsViewModel is { } settings)
            {
                settings.McpHttpUrl = connection.HttpUrl;
                settings.McpIpcServiceName = connection.IpcServiceName;
            }
        }
        catch (Exception exception)
        {
            await logger.TryLogDiagnosticAsync("[ShellMcp][Startup]", "MCP 服务启动失败。", exception);
            try
            {
                await host.StopAsync();
            }
            catch (Exception cleanupError)
            {
                await logger.TryLogDiagnosticAsync("[ShellMcp][Startup]", "MCP 启动失败后释放资源失败。", cleanupError);
            }
        }
    }

    internal static async Task DisposeStartupStateAsync(MainViewModel? mainViewModel,
        IReadOnlyList<WorkTaskItemViewModel> tasks, IReadOnlyList<CodingWorkTaskRuntime> runtimes)
    {
        if (mainViewModel is not null)
        {
            await mainViewModel.DisposeAsync().ConfigureAwait(true);
            return;
        }
        // MainViewModel 尚未接管时，启动代码仍拥有任务及尚未关联任务的运行时。
        foreach (WorkTaskItemViewModel task in tasks)
        {
            task.Detach();
            task.Chat.Dispose();
            task.Sessions.Dispose();
        }
        await Task.WhenAll(runtimes.Select(runtime => runtime.DisposeAsync().AsTask())).ConfigureAwait(true);
    }

    private static string? FormatWorkTaskRecoveryMessage(WorkTaskRecoveryInfo? recoveryInfo)
        => recoveryInfo is null ? null
            : Localizations.Lang.Format(Lang.Current.WorkTask.RecoveryMessage,
                recoveryInfo.AssignedMissingIdCount, recoveryInfo.ReassignedDuplicateIdCount, recoveryInfo.BackupFilePath);
}
