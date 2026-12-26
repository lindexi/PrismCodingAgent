using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Coding.Responses;
using AgentLib.Coding.Settings;
using AgentLib.Coding.Tools;
using AgentLib.Core;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Logging;
using AgentLib.Logging.Sessions;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.Workspace;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

internal sealed partial class CodingWorkTaskRuntime
{
    internal static async Task<CodingWorkTaskRuntime> CreateAsync(CodingChatRoomPaths paths,
        IMainThreadDispatcher mainThreadDispatcher, FileCopilotChatLogger? fileLogger = null,
        ISessionCopilotChatLogger? processLogger = null, CodingChatSettingsService? sharedSettings = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(mainThreadDispatcher);
        paths.EnsureDirectories();
        paths.ConfigurationFile.Refresh();
        var configuration = paths.ConfigurationFile.Exists
            ? await AgentApiManagerConfiguration.FromJsonFileAsync(paths.ConfigurationFile).ConfigureAwait(false)
            : new AgentApiManagerConfiguration();
        var settings = sharedSettings ?? new CodingChatSettingsService(paths);
        if (sharedSettings is null)
            settings.ApplyShellSettings(configuration, await settings.LoadInitialShellSettingsAsync().ConfigureAwait(false));
        var instructions = GetCopilotInstructionsPath(settings.AppliedShellSettings);
        var logger = fileLogger ?? new FileCopilotChatLogger(paths.LogDirectory);
        var store = new FileCopilotChatSessionStore(paths.SessionDirectory.FullName, paths.LogDirectory, processLogger);
        var endpoints = new AgentApiEndpointManager();
        CodingAgent? agent = null;
        try
        {
            endpoints.LoadConfiguration(configuration);
            endpoints.WebProxy = CreateWebProxy(settings.AppliedShellSettings);
            var chat = new CopilotChatManager(logger, store)
            {
                AgentApiEndpointManager = endpoints,
                MainThreadDispatcher = mainThreadDispatcher,
            };
            agent = new CodingAgent(new CodingAgentOptions
            {
                AdditionalToolSources = new List<ICodingWorkspaceToolSource> { new CodingImageAnalysisToolSource(chat) },
                CopilotInstructionsPath = instructions,
            });
            var workspace = new CodingWorkspaceController(mainThreadDispatcher);
            var sessions = new FileCodingChatSessionStore(store, chat, mainThreadDispatcher);
            var runner = new CodingAgentChatRunner(chat, agent, processLogger);
            return new CodingWorkTaskRuntime(paths, settings, logger, chat, agent, workspace, sessions, runner,
                () => new ResponsesCodingChatRunner(chat, new ResponsesCodingAgent(agent, instructions)), processLogger);
        }
        catch
        {
            endpoints.HttpClient?.Dispose();
            if (agent is not null) await agent.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    internal static IWebProxy? CreateWebProxy(CodingChatShellSettings settings) =>
        settings.IsNetworkProxyEnabled && !string.IsNullOrWhiteSpace(settings.NetworkProxyAddress)
            ? new WebProxy(settings.NetworkProxyAddress) { BypassProxyOnLocal = settings.BypassProxyOnLocal }
            : null;

    private static string? GetCopilotInstructionsPath(CodingChatShellSettings settings)
    {
        if (!settings.IsCopilotInstructionsEnabled) return null;
        if (!string.IsNullOrWhiteSpace(settings.CopilotInstructionsPath)) return Path.GetFullPath(settings.CopilotInstructionsPath);
        var path = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "copilot-instructions.md");
        return File.Exists(path) ? path : null;
    }
}
