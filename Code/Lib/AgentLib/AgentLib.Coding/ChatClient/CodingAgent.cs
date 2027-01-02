using AgentLib.Coding.Prompts;
using AgentLib.Coding.SubAgents;
using AgentLib.Coding.Tools;
using AgentLib.Coding.Tools.Documents;
using AgentLib.Coding.Tools.ExecuteCommands;
using AgentLib.Core;
using AgentLib.Logging;
using AgentLib.Model;
using AgentLib.Reducers;
using AgentLib.Tools;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

#pragma warning disable MAAI001

namespace AgentLib.Coding;

/// <summary>
/// 使用固定编程工作流和工作区工具运行代码任务。
/// </summary>
public sealed class CodingAgent : IAsyncDisposable
{
    private readonly string _languageServerCommand;
    private readonly IReadOnlyList<ICodingWorkspaceToolSource> _additionalToolSources;
    private readonly SemaphoreSlim _workspaceCacheGate = new(1, 1);
    private readonly string? _copilotInstructionsPath;
    private CodingWorkspaceCache? _workspaceCache;
    private readonly CancellationTokenSource _disposeCancellationTokenSource = new();
    private int _isDisposed;

    /// <summary>
    /// 创建独占其工作区工具资源的编程代理。
    /// </summary>
    /// <param name="options">代理创建选项。</param>
    public CodingAgent(CodingAgentOptions? options = null)
    {
        options ??= new CodingAgentOptions();
        if (string.IsNullOrWhiteSpace(options.LanguageServerCommand))
        {
            throw new ArgumentException("Language Server 启动命令不能为空。", nameof(options));
        }

        ArgumentNullException.ThrowIfNull(options.AdditionalToolSources);
        ICodingWorkspaceToolSource[] additionalToolSources = [.. options.AdditionalToolSources];
        if (additionalToolSources.Any(static source => source is null))
        {
            throw new ArgumentException("附加工作区工具源不能包含 null。", nameof(options));
        }

        _languageServerCommand = options.LanguageServerCommand;
        _additionalToolSources = additionalToolSources;
        _copilotInstructionsPath = options.CopilotInstructionsPath;
    }

    /// <summary>使用本轮运行上下文运行编程对话。</summary>
    public async Task<ICodingAgentRunResult> RunAsync(CodingRunContext context,
        IReadOnlyList<AIContent> contents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(contents);

        AIContent[] runContents = [.. contents];
        ThrowIfDisposed();
        context = context.NormalizeWorkspacePath();
        CodingChatRunOptions runOptions = context.Options;
        CodingWorkspaceCache? workspaceCache = await GetWorkspaceCacheAsync(context, cancellationToken)
            .ConfigureAwait(false);
        CodingRunWorkspaceContext workspaceContext = CreateRunWorkspaceContext(workspaceCache, context);
        IReadOnlyList<string> prompts = await CodingPromptProvider.BuildAsync
        (
            _copilotInstructionsPath, runOptions, cancellationToken
        ).ConfigureAwait(false);
        CodingSubAgentSessions.Prepare(context.Session, context.ChatClient);
        var delegation = new CodingSubAgentTools(this, context, workspaceCache, prompts);
        return await RunAsync
        (
            context, runContents, workspaceContext.WithTool(delegation.CreateCodingRegistration())
                .WithTool(delegation.CreateThinkingRegistration()),
            prompts, cancellationToken
        ).ConfigureAwait(false);
    }

    internal async Task<ICodingAgentRunResult> RunAsync
    (
        CodingRunContext context,
        IReadOnlyList<AIContent> contents,
        CodingRunWorkspaceContext workspaceContext,
        IReadOnlyList<string> systemPrompts,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(contents);
        CodingChatRunOptions runOptions = context.Options;
        AIContent[] runContents = [.. contents];

        CancellationTokenSource? runCancellationTokenSource = null;
        bool ownershipTransferred = false;
        try
        {
            ThrowIfDisposed();
            runCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource
            (
                cancellationToken,
                _disposeCancellationTokenSource.Token
            );
            CancellationToken runCancellationToken = runCancellationTokenSource.Token;
            runCancellationToken.ThrowIfCancellationRequested();
            CodingRunWorkspaceContext runTools = workspaceContext
                .WithTool(ExecuteCommandTool.CreateRegistration(context))
                .WithTool(ReadDocumentTool.CreateRegistration(context));
            var options = new ChatClientAgentOptions();
            {
                options.ChatOptions ??= new ChatOptions();
                options.ChatOptions.Tools = [.. runTools.Tools];
                options.AIContextProviders = [];
                options.EnableMessageInjection = true;
                options.RequirePerServiceCallChatHistoryPersistence = true;
                if (runOptions.ReasoningEffort is { } effort)
                {
                    options.ChatOptions.Reasoning = new ReasoningOptions { Effort = effort };
                }

                if (runOptions.EnableAutomaticCompression)
                {
                    var compressionClient = context.ModelResolver is { } modelResolver
                        ? await modelResolver.GetChatClientAsync(ModelPurposes.HistoryCompression).ConfigureAwait(false)
                        : context.ChatClient;
                    var reducer = new CopilotChatManagerToolCallChatReducer(compressionClient)
                    {
                        ConditionalCompressionTokenCountThreshold = CodingCompressionThresholds.Conditional,
                        ForcedCompressionTokenCountThreshold = CodingCompressionThresholds.Forced,
                    };
                    var compressionObserver = new CompressionToolCallObserver(context, reducer);
                    options.ChatHistoryProvider = new InMemoryChatHistoryProvider
                    (
                        new InMemoryChatHistoryProviderOptions
                        {
                            ChatReducer = new ToolCallAwareChatReducer(compressionObserver),
                        }
                    );
                }
                else
                {
                    options.ChatHistoryProvider = null;
                }
            }
            ChatClientAgent chatClientAgent = context.ChatClient.AsAIAgent(options);
            var functionInvoker = chatClientAgent.GetService<FunctionInvokingChatClient>()
                                  ?? throw new InvalidOperationException("编程代理未启用工具调用。");
            MessageInjectingChatClient messageInjector = chatClientAgent.GetService<MessageInjectingChatClient>()
                                                         ?? throw new InvalidOperationException("编程代理未启用消息注入。");
            AgentSession agentSession = context.Session.AgentSession
                                        ?? await chatClientAgent.CreateSessionAsync(runCancellationToken).ConfigureAwait(false);
            functionInvoker.AllowConcurrentInvocation = true;
            var invoke = functionInvoker.FunctionInvoker;
            functionInvoker.FunctionInvoker = async (invocation, token) =>
            {
                try
                {
                    var result = await (invoke is null
                        ? invocation.Function.InvokeAsync(invocation.Arguments, token)
                        : invoke(invocation, token)).ConfigureAwait(false);
                    if (result is not DataContent image || !image.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    {
                        return result;
                    }

                    // Chat 的工具结果只支持文本，图片随本批工具结果之后的用户消息发送。
                    string caption = $"附图为工具 {invocation.CallContent.Name} 返回的图片";
                    if (invocation.Arguments.TryGetValue("filePath", out var value) && value?.ToString() is { Length: > 0 } path)
                    {
                        if (invocation.CallContent.Name == "load_image" && !Path.IsPathRooted(path) && context.WorkspacePath is { } workspace)
                        {
                            path = Path.GetFullPath(Path.Join(workspace, path));
                        }
                        caption = $"附图为 {path}";
                    }

                    await messageInjector.EnqueueMessagesAsync(agentSession,
                        [new ChatMessage(ChatRole.User, [new TextContent(caption), image])], token).ConfigureAwait(false);
                    return "图片已加载，将通过后续用户消息提供。";
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    var call = invocation.CallContent;
                    context.Session.Logger.LogDiagnostic("[CodingAgent][InvokeTool]",
                        $"SessionId={context.Session.SessionId:N}; ToolName={call.Name}; CallId={call.CallId}", error);
                    throw;
                }
            };
            context.Session.SetAgentSession(agentSession);
            Task<string?> completionTask = RunCoreAsync
            (
                context,
                runContents,
                chatClientAgent,
                agentSession,
                runTools.ToolRegistrationRegistry,
                systemPrompts,
                runCancellationTokenSource
            );
            ownershipTransferred = true;
            return new ChatClientCodingAgentRunResult
            (
                context.AssistantChatMessage,
                completionTask,
                messageInjector,
                agentSession
            );
        }
        finally
        {
            if (!ownershipTransferred)
            {
                runCancellationTokenSource?.Dispose();
            }
        }
    }

    /// <summary>
    /// 停止当前工作区缓存中的 Roslyn Language Server。
    /// </summary>
    /// <returns>存在活动 Language Server 并已停止时返回 <see langword="true"/>。</returns>
    public Task<bool> StopLanguageServerAsync() =>
        _workspaceCache?.StopLanguageServerAsync() ?? Task.FromResult(false);

    /// <summary>获取此代理使用的工作区文件变更记录器。</summary>
    public WorkspaceFileChangeRecorder FileChangeRecorder { get; } = new();

    internal async Task<CodingWorkspaceCache?> GetWorkspaceCacheAsync
    (
        CodingRunContext context,
        CancellationToken cancellationToken
    )
    {
        string? normalizedPath = context.WorkspacePath;
        await _workspaceCacheGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (AreSameWorkspace(_workspaceCache?.WorkspacePath, normalizedPath))
            {
                return _workspaceCache;
            }

            CodingWorkspaceCache? replacement = normalizedPath is null
                ? null
                : CodingWorkspaceCache.Create
                (
                    normalizedPath,
                    _languageServerCommand,
                    FileChangeRecorder
                );
            CodingWorkspaceCache? previous = _workspaceCache;
            _workspaceCache = replacement;
            if (previous is not null)
            {
                await previous.DisposeAsync().ConfigureAwait(false);
            }

            return replacement;
        }
        finally
        {
            _workspaceCacheGate.Release();
        }
    }

    internal CodingRunWorkspaceContext CreateRunWorkspaceContext
    (
        CodingWorkspaceCache? workspaceCache,
        CodingRunContext context
    )
    {
        if (workspaceCache is null)
        {
            return CodingRunWorkspaceContext.Empty;
        }

        // 最近一次 CLI 日志只属于本次运行，不随工作区共享。
        var dotNetCliTools = new DotNetCliTools(workspaceCache.WorkspacePath);
        List<ToolRegistration> registrations = [.. dotNetCliTools.AsToolRegistrations()];
        if (context.Options.EnableDotNetRun)
        {
            registrations.Add(dotNetCliTools.CreateRunToolRegistration());
        }

        registrations.AddRange(DeepSeekWebToolSource.CreateToolRegistrations(context));
        registrations.AddRange(WindowsSandboxTools.CreateRegistrations(context));
        registrations.AddRange(_additionalToolSources.SelectMany(source => source.CreateToolRegistrations(context)));
        return workspaceCache.CreateRunContext(registrations);
    }

    /// <summary>
    /// 取消关联运行并释放工作区资源；调用方负责先停止并等待运行结束。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Volatile.Write(ref _isDisposed, 1);
        try
        {
            _disposeCancellationTokenSource.Cancel();
            await _workspaceCacheGate.WaitAsync().ConfigureAwait(false);
            try
            {
                CodingWorkspaceCache? cache = _workspaceCache;
                _workspaceCache = null;
                if (cache is not null)
                {
                    await cache.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _workspaceCacheGate.Release();
                _workspaceCacheGate.Dispose();
            }
        }
        finally
        {
            _disposeCancellationTokenSource.Dispose();
        }
    }

    private async Task<string?> RunCoreAsync
    (
        CodingRunContext context,
        IReadOnlyList<AIContent> contents,
        ChatClientAgent chatClientAgent,
        AgentSession agentSession,
        ToolRegistrationRegistry toolRegistrationRegistry,
        IReadOnlyList<string> systemPrompts,
        CancellationTokenSource runCancellationTokenSource
    )
    {
        bool hasResponseUpdate = false;
        try
        {
            await Task.Yield();
            CancellationToken cancellationToken = runCancellationTokenSource.Token;

            CodingSystemPrompt.EnsureSystemPromptInSession(agentSession, systemPrompts);
            ChatMessage[] inputMessages = contents.Count == 0
                ? []
                : [new ChatMessage(ChatRole.User, new List<AIContent>(contents))];

            await foreach (AgentResponseUpdate update in chatClientAgent.RunWithHistoryCompletionAsync
                           (
                               inputMessages,
                               agentSession,
                               context.Session.Logger,
                               cancellationToken
                           ))
            {
                await context.InvokeOutputAsync
                (() =>
                    AppendResponseUpdate(context, update, toolRegistrationRegistry)
                ).ConfigureAwait(false);
                hasResponseUpdate = true;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!hasResponseUpdate)
            {
                await ClearAssistantPlaceholderAsync(context).ConfigureAwait(false);
            }

            string content = context.AssistantChatMessage.Content;
            return string.IsNullOrWhiteSpace(content) ? null : content;
        }
        finally
        {
            try
            {
                if (!hasResponseUpdate)
                {
                    await ClearAssistantPlaceholderAsync(context).ConfigureAwait(false);
                }
            }
            finally
            {
                runCancellationTokenSource.Dispose();
            }
        }
    }

    private static void AppendResponseUpdate
    (
        CodingRunContext context,
        AgentResponseUpdate update,
        ToolRegistrationRegistry registry
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(registry);
        context.Output.ClearPlaceholder();

        foreach (AIContent content in update.Contents)
        {
            switch (content)
            {
                case TextReasoningContent textReasoningContent when !string.IsNullOrEmpty(textReasoningContent.Text):
                    context.Output.AppendReasoning(textReasoningContent.Text);
                    break;
                case TextContent textContent when !string.IsNullOrEmpty(textContent.Text):
                    context.Output.AppendText(textContent.Text);
                    break;
                case FunctionCallContent functionCallContent:
                    context.Output.AppendFunctionCall
                        (functionCallContent, registry.CreatePresentation(functionCallContent));
                    break;
                case FunctionResultContent functionResultContent:
                    context.Output.AppendFunctionResult(functionResultContent);
                    break;
            }
        }

        context.Output.AppendUsageDetails(update.Contents);
    }

    private static Task ClearAssistantPlaceholderAsync(CodingRunContext context) =>
        context.InvokeOutputAsync(context.Output.ClearPlaceholder);

    private static bool AreSameWorkspace(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) && string.IsNullOrWhiteSpace(right))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals
        (
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
        );
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _isDisposed) != 0)
        {
            throw new ObjectDisposedException(nameof(CodingAgent));
        }
    }
}