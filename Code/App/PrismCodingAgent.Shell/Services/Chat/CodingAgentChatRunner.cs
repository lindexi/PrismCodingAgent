using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Coding.Tools;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace PrismCodingAgent.CodingShell.Services.Chat;

internal sealed class CodingAgentChatRunner : ICodingChatRunner
{
    private readonly CopilotChatManager _chatManager;
    private readonly CodingAgent _codingAgent;
    private ICodingAgentRunResult? _activeRun;

    internal CopilotChatMessage? FailedAssistantMessage { get; private set; }

    public CodingAgentChatRunner(CopilotChatManager chatManager, CodingAgent codingAgent)
    {
        ArgumentNullException.ThrowIfNull(chatManager);
        ArgumentNullException.ThrowIfNull(codingAgent);
        _chatManager = chatManager;
        _codingAgent = codingAgent;
    }

    public async Task<ICodingAgentRunResult> RunAsync
    (
        IReadOnlyList<AIContent> contents,
        CodingToolContext toolContext,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(contents);
        ArgumentNullException.ThrowIfNull(toolContext);
        FailedAssistantMessage = null;
        AIContent[] runContents = System.Linq.Enumerable.ToArray(contents);
        var client = await _chatManager.AgentApiEndpointManager.PrimaryModel.GetChatClientAsync()
            .ConfigureAwait(false);
        var userMessage = new CopilotChatMessage(ChatRole.User, runContents);
        var assistantMessage = CopilotChatMessage.CreateAssistant(
            CopilotChatMessage.PlaceholderContent, isPresetInfo: false);
        var context = CreateRunContext(client, assistantMessage, toolContext);
        return await StartAsync(context, runContents, userMessage, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>在原会话和原助手消息上继续已结束的运行，不新增时间线消息。</summary>
    public async Task<ICodingAgentRunResult> ContinueAsync
    (
        CodingToolContext toolContext,
        CopilotChatMessage assistantMessage,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(toolContext);
        ArgumentNullException.ThrowIfNull(assistantMessage);
        CopilotChatSession session = toolContext.Session;
        ArgumentNullException.ThrowIfNull(session.AgentSession);
        FailedAssistantMessage = null;
        var client = await _chatManager.AgentApiEndpointManager.PrimaryModel.GetChatClientAsync()
            .ConfigureAwait(false);
        var context = CreateRunContext(client, assistantMessage, toolContext);
        return await StartAsync(context, [], null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ICodingAgentRunResult> StartAsync(CodingRunContext context, IReadOnlyList<AIContent> contents,
        CopilotChatMessage? userMessage, CancellationToken cancellationToken)
    {
        var chatting = _chatManager.StartChatting();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var session = context.Session;
        ICodingAgentRunResult? run = null;
        try
        {
            run = await _codingAgent.RunAsync(context, contents, cancellation.Token).ConfigureAwait(false);
            _activeRun = run;
            if (userMessage is not null)
            {
                await session.AddMessageAsync(userMessage).ConfigureAwait(false);
                session.Logger.LogMessage(userMessage);
                await session.AddMessageAsync(run.AssistantChatMessage).ConfigureAwait(false);
            }
            return new CompletedCodingAgentRunResult(run.AssistantChatMessage,
                CompleteAndClearActiveRunAsync(run, session, chatting, cancellation));
        }
        catch
        {
            if (run is not null)
            {
                _activeRun = null;
                await CancelAndWaitAsync(run, cancellation, session).ConfigureAwait(false);
            }
            cancellation.Dispose();
            chatting.Dispose();
            throw;
        }
    }

    private static async Task CancelAndWaitAsync(ICodingAgentRunResult run, CancellationTokenSource cancellation,
        CopilotChatSession session)
    {
        try { await cancellation.CancelAsync().ConfigureAwait(false); }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[CodingAgentChatRunner][Cancel]", $"SessionId={session.SessionId}", error);
        }
        try { await run.CompletionTask.ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        catch (Exception error)
        {
            session.Logger.LogDiagnostic("[CodingAgentChatRunner][Wait]", $"SessionId={session.SessionId}", error);
        }
    }

    private CodingRunContext CreateRunContext(IChatClient client, CopilotChatMessage assistantMessage,
        CodingToolContext toolContext) => new(toolContext, client, assistantMessage)
        {
            ModelResolver = _chatManager.AgentApiEndpointManager,
        };

    public async Task<bool> TryCompactConversationAsync(AgentLib.Model.CopilotChatSession session,
        string? instructions, CancellationToken cancellationToken)
    {
        if (session.AgentSession is null) return false;
        await _chatManager.ReduceSessionAsync(chatReducer: null, requestText: instructions,
            additionalPrompt: instructions, cancellationToken: cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task InjectMessageAsync
    (
        IReadOnlyList<AIContent> contents,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(contents);
        ICodingAgentRunResult activeRun = _activeRun
                                         ?? throw new InvalidOperationException("当前没有正在运行的编程代理。");
        return CodingChatInterruption.InjectAndDisplayAsync(activeRun, contents,
            _chatManager.MainThreadDispatcher, cancellationToken);
    }

    private async Task<string?> CompleteAndClearActiveRunAsync(ICodingAgentRunResult run, CopilotChatSession session,
        IDisposable chatting, CancellationTokenSource cancellation)
    {
        using var chatScope = chatting;
        using var runCancellation = cancellation;
        try { return await run.CompletionTask.ConfigureAwait(false); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            FailedAssistantMessage = run.AssistantChatMessage;
            throw;
        }
        finally
        {
            _activeRun = null;
            session.Logger.LogMessage(run.AssistantChatMessage);
        }
    }
}