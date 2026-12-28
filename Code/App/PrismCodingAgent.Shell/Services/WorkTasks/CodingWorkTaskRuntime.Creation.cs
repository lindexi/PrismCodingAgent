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
using PrismCodingAgent.CodingShell.Services.Applications;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.Workspace;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

internal sealed partial class CodingWorkTaskRuntime
{
    internal static async Task<CodingWorkTaskRuntime> CreateAsync(CodingAgentApplication application)
    {
        var settings = application.Settings;
        var instructions = GetCopilotInstructionsPath(settings.AppliedShellSettings);
        var mainThreadDispatcher = application.Dispatcher;
        var logger = application.FileLogger;
        var processLogger = application.ProcessLogger;
        var store = application.History;
        var endpoints = new AgentApiEndpointManager();
        CodingAgent? agent = null;
        try
        {
            endpoints.LoadConfiguration(settings.AppliedModelConfiguration);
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
            return new CodingWorkTaskRuntime(application.Paths, settings, logger, chat, agent, workspace, sessions, runner,
                () => new ResponsesCodingChatRunner(chat, new ResponsesCodingAgent(agent, instructions)), processLogger);
        }
        catch (Exception creationError)
        {
            try
            {
                endpoints.HttpClient?.Dispose();
                if (agent is not null) await agent.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanupError) { throw new AggregateException(creationError, cleanupError); }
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
