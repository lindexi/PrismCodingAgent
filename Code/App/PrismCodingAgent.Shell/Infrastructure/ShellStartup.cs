using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Logging;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Services.Applications;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Infrastructure;

internal static class ShellStartup
{
    internal static async Task<MainViewModel> InitializeAsync(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher)
    {
        var application = await CodingAgentApplication.OpenAsync(paths, dispatcher);
        var processLogger = application.ProcessLogger;
        MainViewModel? model = null;
        try
        {
            await processLogger.TryLogDiagnosticAsync("[App][Startup]", $"Main ProcessId={Environment.ProcessId}");
            Lang.SwitchLanguage(ShellLanguage.Normalize(application.Settings.AppliedShellSettings.LanguageTag));
            await DefaultAbilityInstaller.InstallOnceAsync(paths.AbilitiesDirectory);
            var abilities = new AbilityCatalog(paths.AbilitiesDirectory, processLogger);
            await abilities.RefreshAsync();
            await application.WorkTasks[0].RequireRuntime().RestorePendingSessionAsync();
            model = MainViewModel.Create(application, abilities, FormatWorkTaskRecoveryMessage(application.RecoveryInfo));
            await model.InitializeSettingsAsync();
            return model;
        }
        catch (Exception startupError)
        {
            try
            {
                try { if (model is not null) await model.DisposeAsync(); }
                finally { await application.DisposeAsync(); }
            }
            catch (Exception cleanupError) { throw new AggregateException(startupError, cleanupError); }
            throw;
        }
    }

    internal static async Task<ShellMcpHost?> StartMcpAsync(MainViewModel shell,
        ISessionCopilotChatLogger? logger)
    {
        var host = new ShellMcpHost(shell.Application, logger);
        try
        {
            McpConnectionInfo connection = await host.StartAsync();
            if (shell.SettingsViewModel is { } settings)
            {
                settings.McpHttpUrl = connection.HttpUrl;
                settings.McpIpcServiceName = connection.IpcServiceName;
            }
            return host;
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
            return null;
        }
    }

    internal static async Task DisposeStartupStateAsync(MainViewModel? mainViewModel,
        IReadOnlyList<WorkTaskItemViewModel> tasks, IReadOnlyList<CodingWorkTaskRuntime> runtimes)
    {
        if (mainViewModel is not null)
        {
            await mainViewModel.DisposeAsync();
            return;
        }
        foreach (WorkTaskItemViewModel task in tasks)
        {
            task.Detach();
            task.Chat.Dispose();
            task.Sessions.Dispose();
        }
        await Task.WhenAll(runtimes.Select(runtime => runtime.DisposeAsync().AsTask()));
    }

    private static string? FormatWorkTaskRecoveryMessage(WorkTaskRecoveryInfo? recoveryInfo)
        => recoveryInfo is null ? null
            : Lang.Format(Lang.Current.WorkTask.RecoveryMessage,
                recoveryInfo.AssignedMissingIdCount, recoveryInfo.ReassignedDuplicateIdCount, recoveryInfo.BackupFilePath);
}
