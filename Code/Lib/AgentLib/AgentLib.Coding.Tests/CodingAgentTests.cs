using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Model;
using AgentLib.Reducers;
using AgentLib.Tools;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using System.Reflection;
using System.Runtime.CompilerServices;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class CodingAgentTests
{
    private static ISessionStorage CreateStorage() => new AgentLib.Logging.Sessions.FileSessionStorage(CreateTestDirectory());

    [TestMethod]
    public async Task WhenToolThrowsThenSessionLogContainsInvocationAndModelCanContinue()
    {
        var directory = Directory.CreateTempSubdirectory();
        var logger = new AgentLib.Logging.FileCopilotChatLogger(directory.FullName);
        var session = new CopilotChatSession(CreateStorage(), Guid.NewGuid(), DateTimeOffset.Now, logger);
        var tool = AIFunctionFactory.Create(FailAsync, "FailTool");
        await using var agent = new CodingAgent(new CodingAgentOptions { AdditionalToolSources = [new FixedToolSource([tool])] });
        var client = new FakeChatClient { OnGetStreamingResponseAsync = (messages, _, _) => ReplyAsync(messages.Last().Role) };

        var context = new CodingRunContext(new CodingToolContext { Session = session, WorkspacePath = directory.FullName },
            client, CopilotChatMessage.CreateAssistant(string.Empty, false));
        var run = await agent.RunAsync(context, [new TextContent("test")]);
        Assert.AreEqual("continued", await run.CompletionTask);

        await logger.DisposeAsync();
        var file = directory.GetFiles($"*_{session.SessionId:N}.log", SearchOption.AllDirectories).Single();
        var log = await File.ReadAllTextAsync(file.FullName);
        StringAssert.Contains(log, "ToolName=FailTool");
        StringAssert.Contains(log, "CallId=failed-call");
        StringAssert.Contains(log, "InvalidOperationException: tool unavailable");

        static Task<string> FailAsync() => Task.FromException<string>(new InvalidOperationException("tool unavailable"));

        static async IAsyncEnumerable<ChatResponseUpdate> ReplyAsync(ChatRole role)
        {
            await Task.Yield();
            yield return role == ChatRole.Tool
                ? new ChatResponseUpdate(ChatRole.Assistant, "continued")
                : new ChatResponseUpdate(ChatRole.Assistant, [new FunctionCallContent("failed-call", "FailTool", new Dictionary<string, object?>())])
                    { FinishReason = ChatFinishReason.ToolCalls };
        }
    }

    [TestMethod(DisplayName = "运行应立即返回流式消息并使用工作区缓存工具")]
    [Timeout(10000)]
    public async Task RunAsyncShouldReturnStreamingMessageAndUseWorkspaceTools()
    {
        string defaultWorkspace = CreateTestDirectory();
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IReadOnlyList<ChatMessage>? capturedMessages = null;
        ChatOptions? capturedOptions = null;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, cancellationToken) => StreamAsync(
                messages,
                options,
                streamStarted,
                releaseStream,
                value => capturedMessages = value,
                value => capturedOptions = value,
                cancellationToken),
        };
        var toolContext = new CodingToolContext
        {
            Session = new CopilotChatSession(CreateStorage()) { WorkspacePath = defaultWorkspace },
            WorkspacePath = "coding-workspace",
        };
        var context = new CodingRunContext(toolContext, client,
            CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, isPresetInfo: false));
        AITool codingTool = AIFunctionFactory.Create(() => "coding", "coding_only");
        await using var agent = CreateAgent(CreateProvider("coding-workspace", [codingTool]));
        IReadOnlyList<AIContent> contents =
        [
            new TextContent("前"),
            new DataContent(new byte[] { 1, 2, 3 }, "image/png"),
            new TextContent("后"),
        ];

        ICodingAgentRunResult result = await agent.RunAsync(
            context,
            contents,
            CancellationToken.None);
        await streamStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.AreSame(context.AssistantChatMessage, result.AssistantChatMessage);
        Assert.IsFalse(result.CompletionTask.IsCompleted);
        string[] toolNames = capturedOptions!.Tools!.Select(tool => tool.Name).ToArray();
        CollectionAssert.Contains(toolNames, "coding_only");
        CollectionAssert.Contains(toolNames, "ExecuteCommand");
        CollectionAssert.Contains(toolNames, "ReadDocument");
        IReadOnlyList<ChatMessage> runMessages = capturedMessages!;
        Assert.HasCount(4, runMessages);
        Assert.AreEqual(ChatRole.System, runMessages[0].Role);
        StringAssert.Contains(runMessages[0].Text, "When asked for your name, you must respond with \"GitHub Copilot\".");
        Assert.IsTrue(runMessages.Take(3).All(message => message.Role == ChatRole.System));
        Assert.AreEqual(ChatRole.User, runMessages[3].Role);
        ChatMessage userMessage = runMessages[3];
        Assert.IsInstanceOfType<TextContent>(userMessage.Contents[0]);
        Assert.IsInstanceOfType<DataContent>(userMessage.Contents[1]);
        Assert.IsInstanceOfType<TextContent>(userMessage.Contents[2]);

        releaseStream.TrySetResult();
        Assert.AreEqual("完成", await result.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.AreEqual("完成", result.AssistantChatMessage.Content);
        DataContent image = (DataContent)userMessage.Contents[1];
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, image.Data.ToArray());
        Assert.AreEqual("image/png", image.MediaType);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task WhenImageToolReturnsThenUserImageFollowsTextToolResult()
    {
        string workspace = CreateTestDirectory();
        string path = Path.Join(workspace, "sample.png");
        byte[] bytes = [1, 2, 3];
        await File.WriteAllBytesAsync(path, bytes);
        ChatMessage[] nextRequest = [];
        var client = new FakeChatClient { OnGetStreamingResponseAsync = (messages, _, _) => ReplyAsync(messages) };
        await using var agent = new CodingAgent();
        var context = new CodingRunContext(new CodingToolContext
        {
            Session = new CopilotChatSession(CreateStorage()), WorkspacePath = workspace,
        }, client, CopilotChatMessage.CreateAssistant(string.Empty, false));

        var run = await agent.RunAsync(context, [new TextContent("test")]);
        await run.CompletionTask;

        Assert.AreEqual(ChatRole.Tool, nextRequest[^2].Role);
        var result = nextRequest[^2].Contents.OfType<FunctionResultContent>().Single();
        Assert.AreEqual("image-call", result.CallId);
        Assert.AreEqual("图片已加载，将通过后续用户消息提供。", result.Result);
        Assert.AreEqual(ChatRole.User, nextRequest[^1].Role);
        Assert.AreEqual($"附图为 {path}", nextRequest[^1].Text);
        var image = nextRequest[^1].Contents.OfType<DataContent>().Single();
        Assert.AreEqual("image/png", image.MediaType);
        CollectionAssert.AreEqual(bytes, image.Data.ToArray());

        async IAsyncEnumerable<ChatResponseUpdate> ReplyAsync(IEnumerable<ChatMessage> messages)
        {
            await Task.Yield();
            if (messages.Any(message => message.Role == ChatRole.Tool))
            {
                nextRequest = messages.ToArray();
                yield return new ChatResponseUpdate(ChatRole.Assistant, "done");
                yield break;
            }

            var call = new FunctionCallContent("image-call", "load_image",
                new Dictionary<string, object?> { ["filePath"] = "sample.png" });
            yield return new ChatResponseUpdate(ChatRole.Assistant, [call]) { FinishReason = ChatFinishReason.ToolCalls };
        }
    }

    [TestMethod(DisplayName = "运行期间注入消息应由实际运行的 Agent 继续处理")]
    [Timeout(10000)]
    public async Task InjectMessageAsyncShouldContinueTheActiveAgentRun()
    {
        var firstCallStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstCall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCallStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IReadOnlyList<ChatMessage>? secondCallMessages = null;
        int callCount = 0;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, cancellationToken) =>
            {
                int currentCall = Interlocked.Increment(ref callCount);
                return currentCall == 1
                    ? WaitThenRespondAsync(firstCallStarted, releaseFirstCall, "首轮完成", cancellationToken)
                    : CaptureAndRespondAsync(messages, secondCallStarted, value => secondCallMessages = value, "插话已处理", cancellationToken);
            },
        };
        await using var agent = CreateAgent(CreateProvider("workspace", []));
        CodingRunContext context = CreateContext(client, new CopilotChatSession(CreateStorage()));

        ICodingAgentRunResult result = await agent.RunAsync(context, "开始任务", "workspace");
        await firstCallStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await result.InjectMessageAsync([new TextContent("人类插话")]);
        releaseFirstCall.TrySetResult();

        await secondCallStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsTrue(secondCallMessages!
            .Any(message => message.Role == ChatRole.User && message.Text == "人类插话"));
        Assert.AreEqual("首轮完成插话已处理", await result.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [TestMethod(DisplayName = "交错流式片段应按到达顺序提交")]
    [Timeout(10000)]
    public async Task RunAsyncShouldAppendInterleavedResponseUpdatesInOrder()
    {
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (_, _, cancellationToken) =>
                InterleavedStreamAsync(cancellationToken),
        };
        await using var agent = CreateAgent(CreateProvider("workspace", []));
        CodingRunContext context = CreateContext(client, new CopilotChatSession(CreateStorage()));

        ICodingAgentRunResult result = await agent.RunAsync(context, "检查顺序", "workspace");
        Assert.AreEqual("正文一正文二", await result.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));

        Assert.HasCount(4, result.AssistantChatMessage.MessageItems);
        Assert.AreEqual("思考一", Assert.IsInstanceOfType<CopilotChatReasoningItem>(result.AssistantChatMessage.MessageItems[0]).Text);
        Assert.AreEqual("正文一", Assert.IsInstanceOfType<CopilotChatTextItem>(result.AssistantChatMessage.MessageItems[1]).Text);
        Assert.AreEqual("思考二", Assert.IsInstanceOfType<CopilotChatReasoningItem>(result.AssistantChatMessage.MessageItems[2]).Text);
        Assert.AreEqual("正文二", Assert.IsInstanceOfType<CopilotChatTextItem>(result.AssistantChatMessage.MessageItems[3]).Text);
    }

    [TestMethod(DisplayName = "连续运行应复用同一个 AgentSession")]
    [Timeout(10000)]
    public async Task RunAsyncShouldReuseExistingAgentSession()
    {
        var observedMessageCounts = new List<int>();
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, cancellationToken) => ImmediateStreamAsync(
                messages,
                observedMessageCounts,
                cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider("workspace", []));
        CodingRunContext firstContext = CreateContext(client, session);

        ICodingAgentRunResult first = await agent.RunAsync(firstContext, "第一轮", "workspace");
        await first.CompletionTask;
        object? firstSession = session.AgentSession;
        Assert.IsNotNull(firstSession);

        CodingRunContext secondContext = CreateContext(client, session);
        ICodingAgentRunResult second = await agent.RunAsync(secondContext, "第二轮", "workspace");
        await second.CompletionTask;

        Assert.AreSame(firstSession, session.AgentSession);
        Assert.HasCount(2, observedMessageCounts);
        Assert.IsGreaterThan(observedMessageCounts[0], observedMessageCounts[1]);
    }

    [TestMethod(DisplayName = "连续运行后会话历史只应保留一个系统提示词")]
    [Timeout(10000)]
    public async Task RunAsyncShouldKeepOnlyOneSystemPromptInSessionHistory()
    {
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, cancellationToken) => ImmediateStreamAsync(
                messages,
                [],
                cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider("workspace", []));

        ICodingAgentRunResult first = await agent.RunAsync(
            CreateContext(client, session),
            "第一轮",
            "workspace");
        await first.CompletionTask;
        ICodingAgentRunResult second = await agent.RunAsync(
            CreateContext(client, session),
            "第二轮",
            "workspace");
        await second.CompletionTask;

        AgentSession agentSession = session.AgentSession!;
        int systemPromptCount = agentSession.TryGetInMemoryChatHistory(out List<ChatMessage>? messages)
            ? messages.Count(message => message.Role == ChatRole.System)
            : 0;
        Assert.AreEqual(3, systemPromptCount);
    }

    [TestMethod(DisplayName = "指定 Copilot 指令文件时应追加到代码系统提示词")]
    [Timeout(10000)]
    public async Task RunAsyncShouldAppendCopilotInstructionsToCodePrompt()
    {
        string instructionsPath = Path.Join(CreateTestDirectory(), "copilot-instructions.md");
        const string instructions = "CUSTOM_COPILOT_INSTRUCTIONS";
        await File.WriteAllTextAsync(instructionsPath, instructions);
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, cancellationToken) => ImmediateStreamAsync(
                messages,
                [],
                cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider("workspace", []), instructionsPath);

        ICodingAgentRunResult result = await agent.RunAsync(
            CreateContext(client, session),
            "测试自定义指令",
            "workspace");
        await result.CompletionTask;

        AgentSession agentSession = session.AgentSession!;
        bool containsInstructions = agentSession.TryGetInMemoryChatHistory(out List<ChatMessage>? messages)
                                    && messages.Any(message =>
                                        message.Role == ChatRole.System
                                        && message.Text.Contains(instructions, StringComparison.Ordinal));
        Assert.IsTrue(containsInstructions);
    }

    [TestMethod(DisplayName = "同一 CodingAgent 允许重叠运行")]
    [Timeout(10000)]
    public async Task RunAsyncShouldAllowOverlappingRuns()
    {
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, cancellationToken) => StreamAsync(
                messages,
                options,
                streamStarted,
                releaseStream,
                _ => { },
                _ => { },
                cancellationToken),
        };
        var firstSession = new CopilotChatSession(CreateStorage());
        var secondSession = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider("workspace", []));
        ICodingAgentRunResult first = await agent.RunAsync(
            CreateContext(client, firstSession),
            "第一轮",
            "workspace");
        await streamStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        CodingRunContext secondContext = CreateContext(client, secondSession);

        ICodingAgentRunResult second = await agent.RunAsync(
            secondContext,
            "第二轮",
            "workspace");

        releaseStream.TrySetResult();
        await first.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2));
        await second.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [TestMethod(DisplayName = "输入快照失败后应允许再次运行")]
    [Timeout(10000)]
    public async Task RunAsyncWhenInputSnapshotFailsShouldAllowNextRun()
    {
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, cancellationToken) => ImmediateStreamAsync(
                messages,
                [],
                cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider("workspace", []));

        var toolContext = new CodingToolContext { Session = session, WorkspacePath = "workspace" };
        var failingContext = new CodingRunContext(toolContext, client,
            CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, isPresetInfo: false));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => agent.RunAsync(
            failingContext, new ThrowingReadOnlyList()));

        ICodingAgentRunResult nextRun = await agent.RunAsync(
            CreateContext(client, session),
            "后续任务",
            "workspace");
        Assert.AreEqual("完成", await nextRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [TestMethod(DisplayName = "模型执行失败应通过完成任务传播原始异常")]
    [Timeout(10000)]
    public async Task RunAsyncWhenModelExecutionFailsShouldPropagateExceptionThroughCompletionTask()
    {
        var expectedException = new InvalidOperationException("模型执行失败。");
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (_, _, _) => throw expectedException,
        };
        await using var agent = new CodingAgent();
        var context = new CodingRunContext(new CodingToolContext { Session = new CopilotChatSession(CreateStorage()) },
            client, CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, isPresetInfo: false));

        ICodingAgentRunResult run = await agent.RunAsync(context, [new TextContent("任务")]);
        InvalidOperationException exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            async () => await run.CompletionTask);

        Assert.AreSame(expectedException, exception);
    }

    [TestMethod(DisplayName = "每轮运行应固定工作区上下文并在下一轮更换缓存")]
    [Timeout(10000)]
    public async Task WorkspacePathChangeShouldApplyToNextRun()
    {
        string firstPath = CreateTestDirectory();
        string secondPath = CreateTestDirectory();
        var firstStreamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IReadOnlyList<AITool>? firstRunTools = null;
        IReadOnlyList<AITool>? secondRunTools = null;
        int runCount = 0;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, cancellationToken) => CaptureWorkspaceToolsAsync(
                messages,
                options,
                Interlocked.Increment(ref runCount),
                firstStreamStarted,
                releaseFirstStream,
                tools => firstRunTools = tools,
                tools => secondRunTools = tools,
                cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent(new CodingAgentOptions
        {
            LanguageServerCommand = $"missing-roslyn-{Guid.NewGuid():N}",
            AdditionalToolSources = [new WorkspaceNamedToolSource()],
        });

        ICodingAgentRunResult firstRun = await agent.RunAsync(
            CreateContext(client, session),
            "第一轮",
            firstPath);
        await firstStreamStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        CollectionAssert.Contains(
            firstRunTools!.Select(tool => tool.Name).ToArray(),
            $"tool_{Path.GetFileName(firstPath)}");

        releaseFirstStream.TrySetResult();
        Assert.AreEqual("完成", await firstRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));

        ICodingAgentRunResult secondRun = await agent.RunAsync(
            CreateContext(client, session),
            "第二轮",
            secondPath);
        Assert.AreEqual("完成", await secondRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
        CollectionAssert.Contains(
            secondRunTools!.Select(tool => tool.Name).ToArray(),
            $"tool_{Path.GetFileName(secondPath)}");
    }

    [TestMethod(DisplayName = "下一轮应按生效配置重新装配沙盒工具")]
    [Timeout(10000)]
    public async Task SandboxConfigurationUpdateShouldApplyToNextRun()
    {
        string workspacePath = CreateTestDirectory();
        var firstRunStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IReadOnlyList<AITool>? firstRunTools = null;
        IReadOnlyList<AITool>? secondRunTools = null;
        int runCount = 0;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, cancellationToken) => CaptureWorkspaceToolsAsync(
                messages,
                options,
                Interlocked.Increment(ref runCount),
                firstRunStarted,
                releaseFirstRun,
                tools => firstRunTools = tools,
                tools => secondRunTools = tools,
                cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        var context = CreateContext(client, session);
        var enabledContext = context.WithToolContext(context.ToolContext with
        {
            Settings = new AgentLib.Coding.Settings.CodingChatShellSettings { IsWindowsSandboxEnabled = true },
        });
        await using var agent = new CodingAgent(new CodingAgentOptions
        {
            LanguageServerCommand = $"missing-roslyn-{Guid.NewGuid():N}",
        });

        ICodingAgentRunResult firstRun = await agent.RunAsync(
            enabledContext,
            "第一轮",
            workspacePath);
        await firstRunStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsTrue(firstRunTools!.Any(tool => tool.Name == "execute_in_windows_sandbox"));
        releaseFirstRun.TrySetResult();
        Assert.AreEqual("完成", await firstRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
        var nextContext = CreateContext(client, session);
        ICodingAgentRunResult secondRun = await agent.RunAsync(
            nextContext.WithToolContext(nextContext.ToolContext with
            {
                Settings = new AgentLib.Coding.Settings.CodingChatShellSettings { IsWindowsSandboxEnabled = false },
            }),
            "第二轮",
            workspacePath);
        Assert.AreEqual("完成", await secondRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));

        Assert.IsFalse(secondRunTools!.Any(tool => tool.Name == "execute_in_windows_sandbox"));
    }

    [TestMethod(DisplayName = "模型未返回更新时应清除助手占位符并返回空回复")]
    [Timeout(10000)]
    public async Task RunAsyncWhenModelReturnsNoUpdatesShouldClearPlaceholder()
    {
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (_, _, cancellationToken) => EmptyStreamAsync(cancellationToken),
        };
        await using var agent = CreateAgent(CreateProvider("workspace", []));
        CodingRunContext context = CreateContext(client, new CopilotChatSession(CreateStorage()));

        ICodingAgentRunResult result = await agent.RunAsync(context, "任务", "workspace");

        Assert.IsNull(await result.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.IsTrue(string.IsNullOrEmpty(result.AssistantChatMessage.Content));
        Assert.AreSame(context.AssistantChatMessage, result.AssistantChatMessage);
    }

    [TestMethod(DisplayName = "运行取消后应允许后续运行")]
    [Timeout(10000)]
    public async Task RunAsyncWhenCanceledShouldAllowNextRun()
    {
        string workspacePath = CreateTestDirectory();
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int runCount = 0;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, cancellationToken) =>
                Interlocked.Increment(ref runCount) == 1
                    ? WaitForCancellationAsync(messages, options, streamStarted, cancellationToken)
                    : ImmediateStreamAsync(messages, [], cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider(workspacePath, []));
        using var cancellationTokenSource = new CancellationTokenSource();
        ICodingAgentRunResult canceledRun = await agent.RunAsync(
            CreateContext(client, session),
            "取消任务",
            workspacePath,
            cancellationToken: cancellationTokenSource.Token);
        await streamStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellationTokenSource.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await canceledRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
        ICodingAgentRunResult nextRun = await agent.RunAsync(
            CreateContext(client, session),
            "后续任务",
            workspacePath);

        Assert.AreEqual("完成", await nextRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [TestMethod(DisplayName = "运行异常后应允许后续运行")]
    [Timeout(10000)]
    public async Task RunAsyncWhenModelFailsShouldAllowNextRun()
    {
        string workspacePath = CreateTestDirectory();
        int runCount = 0;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, cancellationToken) =>
                Interlocked.Increment(ref runCount) == 1
                    ? ThrowingStreamAsync(new InvalidOperationException("模型失败"), cancellationToken)
                    : ImmediateStreamAsync(messages, [], cancellationToken),
        };
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = CreateAgent(CreateProvider(workspacePath, []));
        ICodingAgentRunResult failedRun = await agent.RunAsync(
            CreateContext(client, session),
            "失败任务",
            workspacePath);

        InvalidOperationException exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
            await failedRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
        ICodingAgentRunResult nextRun = await agent.RunAsync(
            CreateContext(client, session),
            "后续任务",
            workspacePath);

        Assert.AreEqual("模型失败", exception.Message);
        Assert.AreEqual("完成", await nextRun.CompletionTask.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [TestMethod(DisplayName = "释放应取消关联运行")]
    [Timeout(10000)]
    public async Task DisposeAsyncShouldCancelAssociatedRun()
    {
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, _) => StreamIgnoringCancellationAsync(
                messages,
                options,
                streamStarted,
                releaseStream),
        };
        var session = new CopilotChatSession(CreateStorage());
        var agent = CreateAgent(CreateProvider("workspace", []));
        ICodingAgentRunResult run = await agent.RunAsync(
            CreateContext(client, session),
            "任务",
            "workspace");
        await streamStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await agent.DisposeAsync();

        releaseStream.TrySetResult();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await run.CompletionTask);
    }

    [TestMethod]
    public async Task CompressionToolCallObserverShouldAppendAssistantSummary()
    {
        var client = new FakeChatClient
        {
            OnGetResponseAsync = (_, _, _) => Task.FromResult(new ChatResponse(
            [
                new ChatMessage(ChatRole.System, "系统消息"),
                new ChatMessage(ChatRole.Assistant, "摘要一"),
                new ChatMessage(ChatRole.Assistant, "摘要二"),
            ])),
        };
        var reducer = new CopilotChatManagerToolCallChatReducer(client)
        {
            ConditionalCompressionTokenCountThreshold = 1,
            ForcedCompressionTokenCountThreshold = 1,
        };
        var assistantMessage = CopilotChatMessage.CreateAssistant(
            CopilotChatMessage.PlaceholderContent,
            isPresetInfo: false);
        var context = new CodingRunContext(new CodingToolContext { Session = new CopilotChatSession(CreateStorage()) },
            client, assistantMessage);
        var observer = new CompressionToolCallObserver(context, reducer);

        await observer.ReduceAsync(
            [new ChatMessage(ChatRole.Assistant, "需要压缩")],
            CancellationToken.None);

        CopilotChatToolItem toolItem = assistantMessage.MessageItems.OfType<CopilotChatToolItem>().Single();
        Assert.AreEqual("摘要一" + Environment.NewLine + "摘要二", toolItem.OutputText);
    }

    [TestMethod]
    public async Task CompressionToolCallObserverShouldAppendExceptionText()
    {
        var expectedException = new InvalidOperationException("压缩失败");
        var client = new FakeChatClient
        {
            OnGetResponseAsync = (_, _, _) => Task.FromException<ChatResponse>(expectedException),
        };
        var reducer = new CopilotChatManagerToolCallChatReducer(client)
        {
            ConditionalCompressionTokenCountThreshold = 1,
            ForcedCompressionTokenCountThreshold = 1,
        };
        var assistantMessage = CopilotChatMessage.CreateAssistant(
            CopilotChatMessage.PlaceholderContent,
            isPresetInfo: false);
        var context = new CodingRunContext(new CodingToolContext { Session = new CopilotChatSession(CreateStorage()) },
            client, assistantMessage);
        var observer = new CompressionToolCallObserver(context, reducer);

        await observer.ReduceAsync(
            [new ChatMessage(ChatRole.Assistant, "需要压缩")],
            CancellationToken.None);

        CopilotChatToolItem toolItem = assistantMessage.MessageItems.OfType<CopilotChatToolItem>().Single();
        Assert.AreEqual(expectedException.ToString(), toolItem.OutputText);
    }

    private static CodingAgent CreateAgent(
        CodingAgentOptions options,
        string? copilotInstructionsPath = null) =>
        new(options with { CopilotInstructionsPath = copilotInstructionsPath });

    private static CodingAgentOptions CreateProvider(
        string workspacePath,
        IReadOnlyList<AITool> tools)
    {
        Directory.CreateDirectory(Path.GetFullPath(workspacePath));
        return new CodingAgentOptions
        {
            LanguageServerCommand = $"missing-roslyn-{Guid.NewGuid():N}",
            AdditionalToolSources = tools.Count == 0 ? [] : [new FixedToolSource(tools)],
        };
    }

    private static CodingRunContext CreateContext(FakeChatClient client, CopilotChatSession session) =>
        new(new CodingToolContext { Session = session }, client,
            CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, isPresetInfo: false));

    private static async IAsyncEnumerable<ChatResponseUpdate> InterleavedStreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ChatResponseUpdate[] updates =
        [
            new(ChatRole.Assistant, [new TextReasoningContent("思考一")]),
            new(ChatRole.Assistant, [new TextContent("正文一")]),
            new(ChatRole.Assistant, [new TextReasoningContent("思考二")]),
            new(ChatRole.Assistant, [new TextContent("正文二")]),
        ];

        foreach (ChatResponseUpdate update in updates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return update;
            await Task.Yield();
        }
    }

    private sealed class FixedToolSource(IReadOnlyList<AITool> tools) : ICodingWorkspaceToolSource
    {
        public IReadOnlyList<ToolRegistration> CreateToolRegistrations(CodingRunContext context) =>
            tools.Select(tool => new ToolRegistration(tool)).ToArray();
    }

    private sealed class WorkspaceNamedToolSource : ICodingWorkspaceToolSource
    {
        public IReadOnlyList<ToolRegistration> CreateToolRegistrations(CodingRunContext context)
        {
            string workspacePath = context.WorkspacePath
                ?? throw new ArgumentException("A workspace path is required to name the test tool.", nameof(context));
            return
            [
                new(AIFunctionFactory.Create(
                    () => workspacePath,
                    $"tool_{Path.GetFileName(workspacePath)}")),
            ];
        }
    }

    private static TaskCompletionSource CompletedTaskSource()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        completion.TrySetResult();
        return completion;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        TaskCompletionSource streamStarted,
        TaskCompletionSource releaseStream,
        Action<IReadOnlyList<ChatMessage>> captureMessages,
        Action<ChatOptions?> captureOptions,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        captureMessages(messages.ToArray());
        captureOptions(options);
        streamStarted.TrySetResult();
        await releaseStream.Task.WaitAsync(cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("完成")]);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> WaitForCancellationAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        TaskCompletionSource streamStarted,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _ = messages;
        _ = options;
        streamStarted.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        yield break;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> ThrowingStreamAsync(
        Exception exception,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();
        throw exception;
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> CaptureWorkspaceToolsAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        int runNumber,
        TaskCompletionSource firstStreamStarted,
        TaskCompletionSource releaseFirstStream,
        Action<IReadOnlyList<AITool>> captureFirstRunTools,
        Action<IReadOnlyList<AITool>> captureSecondRunTools,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _ = messages;
        IReadOnlyList<AITool> tools = options?.Tools?.ToArray() ?? [];
        if (runNumber == 1)
        {
            captureFirstRunTools(tools);
            firstStreamStarted.TrySetResult();
            await releaseFirstStream.Task.WaitAsync(cancellationToken);
        }
        else
        {
            captureSecondRunTools(tools);
        }

        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("完成")]);
    }

    private sealed class TrackingAsyncDisposable : IAsyncDisposable
    {
        public int DisposeCount { get; private set; }

        public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            Disposed.TrySetResult();
            return default;
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> WaitThenRespondAsync(
        TaskCompletionSource started,
        TaskCompletionSource release,
        string response,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        started.TrySetResult();
        await release.Task.WaitAsync(cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(response)]);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> CaptureAndRespondAsync(
        IEnumerable<ChatMessage> messages,
        TaskCompletionSource started,
        Action<IReadOnlyList<ChatMessage>> capture,
        string response,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        capture(messages.ToArray());
        started.TrySetResult();
        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(response)]);
        await Task.CompletedTask;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> ImmediateStreamAsync(
        IEnumerable<ChatMessage> messages,
        ICollection<int> observedMessageCounts,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        observedMessageCounts.Add(messages.Count());
        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("完成")]);
        await Task.CompletedTask;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> EmptyStreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask;
        yield break;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> StreamIgnoringCancellationAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        TaskCompletionSource streamStarted,
        TaskCompletionSource releaseStream)
    {
        _ = messages;
        _ = options;
        streamStarted.TrySetResult();
        await releaseStream.Task;
        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("完成")]);
    }

    private sealed class ThrowingReadOnlyList : IReadOnlyList<AIContent>
    {
        public AIContent this[int index] => throw new InvalidOperationException("无法读取输入内容。");

        public int Count => 1;

        public IEnumerator<AIContent> GetEnumerator() =>
            throw new InvalidOperationException("无法枚举输入内容。");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static string CreateTestDirectory()
    {
        string path = Path.Join(AppContext.BaseDirectory, nameof(CodingAgentTests), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
