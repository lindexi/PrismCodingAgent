using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Core;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Logging;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.Services.Workspace;

namespace PrismCodingAgent.CodingShell.Services.WorkTasks;

/// <summary>
/// 保存由 Shell 组合根创建的核心运行时对象。
/// </summary>
internal sealed partial class CodingWorkTaskRuntime : IAsyncDisposable
{
    private readonly Lazy<ICodingChatRunner> _responsesRunner;

    internal CodingWorkTaskRuntime(CodingChatRoomPaths paths, CodingChatSettingsService settings,
        FileCopilotChatLogger logger, CopilotChatManager chat, CodingAgent agent, CodingWorkspaceController workspace,
        ICodingChatSessionStore sessions, ICodingChatRunner runner, Func<ICodingChatRunner> createResponsesRunner,
        ISessionCopilotChatLogger? processLogger = null)
    {
        Paths = paths;
        SettingsService = settings;
        ChatLogger = logger;
        ChatManager = chat;
        CodingAgent = agent;
        WorkspaceController = workspace;
        Controller = new CodingWorkTaskController(chat, sessions, runner, workspace, agent,
            processLogger: processLogger, settingsService: settings);
        _responsesRunner = new(createResponsesRunner);
    }

    internal CodingChatRoomPaths Paths { get; }
    internal AgentApiEndpointManager EndpointManager => ChatManager.AgentApiEndpointManager;
    internal FileCopilotChatLogger ChatLogger { get; }
    internal CopilotChatManager ChatManager { get; }
    internal CodingAgent CodingAgent { get; }
    internal ICodingChatRunner ResponsesRunner => _responsesRunner.Value;
    internal CodingWorkTaskController Controller { get; }
    internal CodingWorkspaceController WorkspaceController { get; }
    internal CodingChatSettingsService SettingsService { get; }

    internal CodingChatRunOptions RunOptions { get; } = new() { EnableAutomaticCompression = false };
    internal bool IsResponsesApiEnabled { get; set; }
    internal ICodingChatRunner Runner => IsResponsesApiEnabled ? ResponsesRunner : Controller.CodingRunner;
    internal bool IsWorking => !Controller.CanChangeSession || WorkspaceController.IsChangingWorkspace || _restoring is { IsCompleted: false };
    private Guid? _pendingSessionId;
    private Task? _restoring;
    internal Guid LastSessionId => _pendingSessionId ?? Controller.SelectedSessionId;
    internal event Action<CodingWorkTaskRuntime>? ModelsChanged;

    internal void InitializeTask(CodingAgentWorkTask task)
    {
        _pendingSessionId = task.Info.LastSessionId;
        Controller.SetWorkTask(task);
    }

    internal Task RestorePendingSessionAsync()
    {
        if (_pendingSessionId is not Guid id) return Task.CompletedTask;
        if (_restoring is not { IsCompleted: false }) _restoring = ResumeAsync(id);
        return _restoring;
    }

    internal void ClearPendingSession() => _pendingSessionId = null;

    private async Task ResumeAsync(Guid id)
    {
        await Controller.ResumeSessionAsync(id);
        _pendingSessionId = null;
    }

    internal static string GetModelName(ILanguageModel model)
    {
        string provider = model.ModelDefinition.Provider;
        string name = model.ModelDefinition.ModelName;
        return string.IsNullOrWhiteSpace(provider) ? name : $"{provider}/{name}";
    }

    internal string? SelectedModelName => EndpointManager.GetSupportedModels().Count == 0
        ? null : GetModelName(EndpointManager.PrimaryModel);

    public string ModelDisplayName => SelectedModelName ?? string.Empty;

    internal void NotifyModelsChanged() => ModelsChanged?.Invoke(this);

    internal bool TrySelectModel(string? name)
    {
        var model = EndpointManager.GetSupportedModels().FirstOrDefault(item => GetModelName(item) == name);
        if (model is null) return false;
        EndpointManager.PrimaryModel = model;
        return true;
    }

    internal async Task RestoreConfigurationAsync(WorkTaskInfo record, bool validatePath)
    {
        if (!validatePath || !string.IsNullOrWhiteSpace(record.WorkspacePath))
            await WorkspaceController.ChangeWorkspaceAsync(record.WorkspacePath, validatePath: validatePath);
        TrySelectModel(record.ModelReference);
        RunOptions.ReasoningEffort = record.ReasoningEffort;
    }

    internal void ApplyModelConfiguration(AgentApiManagerConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        EndpointManager.WebProxy = CreateWebProxy(SettingsService.AppliedShellSettings);
        string? selected = SelectedModelName;
        if (configuration.OpenAIConfigurationList is null || !System.Linq.Enumerable.Any(configuration.OpenAIConfigurationList,
                provider => provider.ModelDefinitions is { Count: > 0 }))
        {
            var models = System.Linq.Enumerable.ToArray(EndpointManager.GetSupportedModels());
            EndpointManager.UnregisterLanguageModelProvider(new RegisteredModels(models));
        }
        else
        {
            EndpointManager.ReplaceConfiguration(configuration);
        }
        TrySelectModel(selected);
    }

    private sealed class RegisteredModels(System.Collections.Generic.IReadOnlyList<ILanguageModel> models) : ILanguageModelProvider
    {
        public System.Collections.Generic.IReadOnlyList<ILanguageModel> GetSupportedModels() => models;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        var failures = new List<Exception>();
        try { if (_restoring is { IsCompleted: false }) await _restoring; }
        catch (Exception error) { failures.Add(error); }
        try { await Controller.StopAndWaitAsync(); }
        catch (Exception error) { failures.Add(error); }
        try { await CodingAgent.DisposeAsync().ConfigureAwait(false); }
        catch (Exception error) { failures.Add(error); }
        try { EndpointManager.HttpClient?.Dispose(); }
        catch (Exception error) { failures.Add(error); }
        if (failures.Count != 0) throw new AggregateException("Failed to release work task resources.", failures);
    }
}