using AgentLib.Coding.Tools;
using AgentLib.Core;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Model;
using AgentLib.Tools;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class CodingSubAgentOutputTests
{
    private const string CodingSessionsKey = "AgentLib.Coding.SubAgentSessions";

    private static ISessionStorage CreateStorage() => new AgentLib.Logging.Sessions.FileSessionStorage(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")));

    private static async Task<AgentSession> ReadChildAsync(CopilotChatSession session, System.Text.Json.JsonElement index)
    {
        using Stream stream = session.AdditionalInfo.Storage.OpenRead(index.GetProperty("worker").GetString()!);
        using var document = await System.Text.Json.JsonDocument.ParseAsync(stream);
        return await new ChatClientAgent(new FakeChatClient()).DeserializeSessionAsync(document.RootElement);
    }

    [TestMethod]
    public async Task ListingSubAgentsAfterDelegationReturnsTheChildNameToTheModel()
    {
        var scenario = new Scenario(listSubAgents: true);
        await using var agent = new CodingAgent();

        var run = await scenario.StartAsync(agent, childName: "reviewer");
        await run.CompletionTask;

        using var result = System.Text.Json.JsonDocument.Parse(scenario.ParentResult!);
        Assert.AreEqual("reviewer", result.RootElement.GetProperty("SessionAgents").EnumerateArray().Single().GetString());
        Assert.AreEqual(0, result.RootElement.GetProperty("WorkTaskAgents").GetArrayLength());
    }

    [TestMethod]
    [DataRow(false, true, 2)]
    [DataRow(false, false, 0)]
    [DataRow(true, true, 2)]
    [DataRow(true, false, 0)]
    public async Task DelegationShouldUseConfiguredModelOnlyForChildRequests(bool thinking, bool configureChildModel, int expectedChildCalls)
    {
        var scenario = new Scenario(useThinking: thinking);
        await using var agent = new CodingAgent();

        var run = await scenario.StartAsync(agent, configureChildModel: configureChildModel);
        string? result = await run.CompletionTask;

        Assert.AreEqual(("parent done", "submitted", expectedChildCalls),
            (result, scenario.ParentResult, scenario.DedicatedModelCalls));
    }

    [TestMethod]
    [DataRow(true, null)]
    [DataRow(true, ReasoningEffort.Low)]
    [DataRow(false, null)]
    public async Task DelegationShouldUseConfiguredEffortOrInheritOnlyWhenUsingTheParentModel(bool configureChildModel, ReasoningEffort? childEffort)
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();

        var run = await scenario.StartAsync(agent, configureChildModel: configureChildModel,
            reasoningEffort: ReasoningEffort.High, childEffort: childEffort);
        await run.CompletionTask;

        ReasoningEffort? expectedChildEffort = configureChildModel ? childEffort : ReasoningEffort.High;
        Assert.AreEqual(("submitted", expectedChildEffort, (ReasoningEffort?)ReasoningEffort.High),
            (scenario.ParentResult, scenario.ChildReasoningEffort, scenario.ParentReasoningEffort));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DelegationShouldRegisterWorkspaceToolsForTheChildSession(bool thinking)
    {
        var workspace = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        var parentSession = new CopilotChatSession(CreateStorage());
        var toolSource = new SessionRecordingToolSource();
        await using var agent = new CodingAgent(new CodingAgentOptions { AdditionalToolSources = [toolSource] });

        var run = await new Scenario(useThinking: thinking).StartAsync(agent, session: parentSession, workspacePath: workspace.FullName);
        await run.CompletionTask;

        Assert.AreEqual(2, toolSource.Sessions.Distinct().Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SameNameDoesNotShareHistoryBetweenCodingAndThinking(bool useThinking)
    {
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        var firstRun = await new Scenario(useThinking: !useThinking, childTask: "first task").StartAsync(agent, session: session);
        await firstRun.CompletionTask;
        var scenario = new Scenario(useThinking: useThinking, childTask: "second task");

        var secondRun = await scenario.StartAsync(agent, session: session);
        await secondRun.CompletionTask;

        CollectionAssert.AreEqual(new[] { "second task 1" },
            scenario.FirstChildUserMessages?.Select(message => message.Text).ToArray());
    }

    [TestMethod]
    public async Task CodingDelegationDoesNotUseTheReasoningPurposeModel()
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();

        var run = await scenario.StartAsync(agent, configureChildModel: true, configuredPurpose: ModelPurposes.Reasoning);
        await run.CompletionTask;

        Assert.AreEqual(("submitted", 0), (scenario.ParentResult, scenario.DedicatedModelCalls));
    }

    [TestMethod]
    [DataRow(true, "parent-model", "Fake")]
    [DataRow(false, "parent-model", "parent-model")]
    [DataRow(false, null, "")]
    public async Task DelegationShouldDisplayTheModelUsedByTheChild(bool configureChildModel, string? parentModelId,
        string expectedModel)
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();
        var run = await scenario.StartAsync(agent, configureChildModel: configureChildModel, parentModelId: parentModelId);
        await run.CompletionTask;

        Assert.AreEqual(expectedModel, scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().SecondaryText);
    }

    [TestMethod]
    [Timeout(15000)]
    public async Task WhenChildIsStreamingThenParentTreeContainsTextBeforeCompletion()
    {
        var scenario = new Scenario(pause: true);
        await using var agent = new CodingAgent();
        ICodingAgentRunResult run = await scenario.StartAsync(agent);
        await scenario.StreamPaused.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            CopilotChatMessage child = scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().Details!;
            Assert.AreEqual("child text", child.MessageItems.OfType<CopilotChatTextItem>().Single().Text);
            Assert.IsFalse(run.CompletionTask.IsCompleted);
        }
        finally
        {
            scenario.Release.TrySetResult();
        }
        await run.CompletionTask;
    }

    [TestMethod]
    [Timeout(15000)]
    public async Task WhenChildIsStreamingThenToolPresentationContainsItsName()
    {
        var scenario = new Scenario(pause: true);
        await using var agent = new CodingAgent();
        ICodingAgentRunResult run = await scenario.StartAsync(agent, childName: "reviewer");
        await scenario.StreamPaused.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.AreEqual("reviewer", scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().PrimaryText);
        }
        finally
        {
            scenario.Release.TrySetResult();
            await run.CompletionTask;
        }
    }

    [TestMethod]
    public async Task WhenImagePathsAreProvidedThenChildReceivesPromptAndImagesInOrder()
    {
        string testRoot = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string workspacePath = Path.Join(testRoot, "workspace");
        Directory.CreateDirectory(workspacePath);
        string outsidePath = Path.Join(testRoot, "outside.ico");
        await File.WriteAllBytesAsync(Path.Join(workspacePath, "inside.png"), [1]);
        await File.WriteAllBytesAsync(outsidePath, [2]);
        var scenario = new Scenario();
        await using var agent = new CodingAgent();

        await (await scenario.StartAsync(agent, workspacePath: workspacePath,
            imageFilePaths: ["inside.png", outsidePath])).CompletionTask;

        CollectionAssert.AreEqual(new object[] { "child task 1", (byte)1, (byte)2 },
            scenario.FirstChildUserMessage?.Contents.Select(content => content switch
            {
                TextContent text => (object)text.Text,
                DataContent image => image.Data.ToArray().Single(),
                _ => content,
            }).ToArray());
    }

    [TestMethod]
    public async Task WhenNamedChildIsReusedThenBothToolPresentationsContainItsName()
    {
        var scenario = new Scenario(delegations: 2);
        await using var agent = new CodingAgent();

        await (await scenario.StartAsync(agent, childName: "reviewer")).CompletionTask;

        CollectionAssert.AreEqual(new[] { "reviewer", "reviewer" },
            scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Select(item => item.PrimaryText).ToArray());
    }

    [TestMethod]
    public async Task WhenChildCompletesThenReasoningAndToolProcessRemainInChild()
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        CopilotChatMessage child = scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().Details!;
        CollectionAssert.AreEqual(new[] { "child reasoning", "ReturnOutputToParent" },
            new[] { child.MessageItems.OfType<CopilotChatReasoningItem>().Single().Text,
                child.MessageItems.OfType<CopilotChatToolItem>().Single().ToolName });
    }

    [TestMethod]
    public async Task WhenSubmissionNeedsSecondRoundThenOutputAndSessionAreReused()
    {
        var scenario = new Scenario(retry: true);
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        CopilotChatMessage child = scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().Details!;
        Assert.AreEqual("child textchild textchild done", string.Concat(child.MessageItems.OfType<CopilotChatTextItem>().Select(item => item.Text)));
        Assert.IsTrue(scenario.RetryContainsFirstRound);
        Assert.AreEqual("submitted", scenario.ParentResult);
    }

    [TestMethod]
    public async Task WhenParentDelegatesTwiceThenIndependentFragmentsAreCreated()
    {
        var scenario = new Scenario(delegations: 2);
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        CopilotChatToolItem[] children = scenario.Message.MessageItems.OfType<CopilotChatToolItem>().ToArray();
        Assert.HasCount(2, children);
        Assert.AreNotSame(children[0].Details!.MessageItems, children[1].Details!.MessageItems);
        Assert.AreNotEqual(children[0].CallId, children[1].CallId);
    }

    [TestMethod]
    public async Task WhenChildIsCanceledThenNoFallbackOrSecondRoundIsDisplayed()
    {
        var scenario = new Scenario(pause: true);
        using var cancellation = new CancellationTokenSource();
        await using var agent = new CodingAgent();
        ICodingAgentRunResult run = await scenario.StartAsync(agent, cancellation.Token);
        await scenario.StreamPaused.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await run.CompletionTask);
        Assert.AreEqual(string.Empty, scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().OutputText);
        Assert.AreEqual(1, scenario.ChildRounds);
    }

    [TestMethod]
    public async Task WhenDispatcherIsCapturedThenAllTreeMutationsAreAwaitedOnDispatcher()
    {
        var dispatcher = new RecordingDispatcher();
        var scenario = new Scenario(dispatcher: dispatcher);
        bool outsideDispatcher = false;
        scenario.Message.MessageItems.CollectionChanged += (_, args) =>
        {
            outsideDispatcher |= !dispatcher.CheckAccess();
            foreach (CopilotChatToolItem tool in args.NewItems?.OfType<CopilotChatToolItem>() ?? [])
            {
                tool.PropertyChanged += (_, e) =>
                {
                    outsideDispatcher |= !dispatcher.CheckAccess();
                    if (e.PropertyName == nameof(CopilotChatToolItem.Details) && tool.Details is { } details)
                    {
                        details.MessageItems.CollectionChanged += (_, _) => outsideDispatcher |= !dispatcher.CheckAccess();
                        details.PropertyChanged += (_, _) => outsideDispatcher |= !dispatcher.CheckAccess();
                    }
                };
            }
        };
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        Assert.IsFalse(outsideDispatcher);
        Assert.IsGreaterThan(0, dispatcher.InvocationCount);
    }

    [TestMethod]
    public async Task WhenDelegationReturnsThenOnlyOneToolItemContainsDetails()
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        Assert.HasCount(1, scenario.Message.MessageItems.OfType<CopilotChatToolItem>());
        Assert.IsEmpty(scenario.Message.MessageItems.OfType<CopilotChatSubAgentItem>());
    }

    [TestMethod]
    public async Task WhenDelegatingThenChildUsesModelCallId()
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        Assert.AreEqual("parent-1", scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().CallId);
    }

    [TestMethod]
    public async Task WhenDelegationReturnsThenOrdinaryToolContainsReturnedOutput()
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        Assert.AreEqual("submitted", scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().OutputText);
    }

    [TestMethod]
    public async Task WhenNeitherRoundSubmitsThenFallbackIsReturnedAsToolResult()
    {
        var scenario = new Scenario(retry: true, fallback: true);
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        Assert.AreEqual("子智能体没有返回任何内容", scenario.ParentResult);
        Assert.AreEqual(2, scenario.ChildRounds);
    }

    [TestMethod]
    public void WhenOutputIsSpecifiedThenCompatibilityMessageRemainsIndependent()
    {
        var message = CopilotChatMessage.CreateAssistant(string.Empty, false);
        CopilotChatSubAgentItem child = message.CreateSubAgentItem("child", "task");
        var compatibilityMessage = CopilotChatMessage.CreateAssistant(string.Empty, false);
        var context = new CodingRunContext(new CodingToolContext { Session = new CopilotChatSession(CreateStorage()) },
            new FakeChatClient(), compatibilityMessage, output: child);
        context.Output.AppendText("stream");
        Assert.AreEqual(string.Empty, context.AssistantChatMessage.Content);
    }

    [TestMethod]
    public void WhenCodingDelegationIsReportedInsideSubAgentThenOrdinaryCardContainsResult()
    {
        var child = new CopilotChatSubAgentItem("outer", "child", "task");
        child.AppendFunctionCall(new FunctionCallContent("call", "InvokeCodingSubAgent", new Dictionary<string, object?>()));
        child.CreateSubAgentItem("InvokeCodingSubAgent", "task", "fragment");
        child.AppendFunctionResult(new FunctionResultContent("call", "submitted"));
        Assert.AreEqual("submitted", child.MessageItems.OfType<CopilotChatToolItem>().Single().OutputText);
    }

    [TestMethod]
    public async Task WhenChildReportsUsageThenUsageBelongsToChildOutput()
    {
        var scenario = new Scenario();
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;
        Assert.AreEqual(7L, scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().Details!.TotalUsageDetails?.InputTokenCount);
    }

    [TestMethod]
    public async Task WhenChildRetriesThenCumulativeUsageStaysOnTheChild()
    {
        var scenario = new Scenario(retry: true);
        await using var agent = new CodingAgent();
        await (await scenario.StartAsync(agent)).CompletionTask;

        var child = scenario.Message.MessageItems.OfType<CopilotChatToolItem>().Single().Details;
        Assert.AreEqual((14L, 6L, (long?)null), (child?.TotalUsageDetails?.InputTokenCount,
            child?.TotalUsageDetails?.OutputTokenCount, scenario.Message.TotalUsageDetails?.InputTokenCount));
    }

    [TestMethod]
    public async Task WhenResponseIsEmptyThenPlaceholderCleanupUsesDispatcher()
    {
        var dispatcher = new RecordingDispatcher();
        var message = CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, false);
        bool outsideDispatcher = false;
        message.MessageItems.CollectionChanged += (_, _) => outsideDispatcher |= !dispatcher.CheckAccess();
        var client = new FakeChatClient { OnGetStreamingResponseAsync = (_, _, _) => EmptyAsync() };
        await using var agent = new CodingAgent();
        var session = new CopilotChatSession(CreateStorage()) { MainThreadDispatcher = dispatcher };
        var context = new CodingRunContext(new CodingToolContext { Session = session }, client, message);
        ICodingAgentRunResult run = await agent.RunAsync(context, [new TextContent("task")]);
        await run.CompletionTask;
        Assert.IsFalse(outsideDispatcher);
        Assert.AreEqual(string.Empty, message.Content);
    }

    [TestMethod]
    public async Task WhenSameNameIsCalledInAnotherParentTurnThenChildHistoryIsPreserved()
    {
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: session)).CompletionTask;
        var nextTurn = new Scenario();

        await (await nextTurn.StartAsync(agent, session: session)).CompletionTask;

        Assert.IsTrue(nextTurn.RetryContainsFirstRound);
    }

    [TestMethod]
    public async Task WhenAdditionalInfoIsSerializedThenItIndexesChildModelResource()
    {
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: session)).CompletionTask;

        var state = await session.AdditionalInfo[CodingSessionsKey].SerializeAsync(session.AdditionalInfo.Storage);
        var restored = await ReadChildAsync(session, state);
        restored.TryGetInMemoryChatHistory(out var messages);

        Assert.IsTrue(messages!.Any(message => message.Role == ChatRole.User && message.Text == "child task 1"));
    }

    [TestMethod]
    public async Task WhenSessionIsSavedToDiskThenNamedChildCanContinueAfterLoading()
    {
        string path = Path.Combine(Path.GetTempPath(), "CodingSubAgentHistory", Guid.NewGuid().ToString("N"));
        var store = new AgentLib.Logging.Sessions.FileCopilotChatSessionStore(path);
        Guid id = Guid.NewGuid();
        DateTimeOffset started = DateTimeOffset.Now;
        var original = new CopilotChatSession(store.CreateStorage(id, started), id, started, new CopilotChatManager().ChatLogger);
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: original)).CompletionTask;
        await store.SaveSessionAsync(original, null);
        var data = await store.LoadSessionAsync(original.SessionId);
        var loaded = new CopilotChatSession(store.CreateStorage(data.SessionId, data.StartedTime), data.SessionId, data.StartedTime, new CopilotChatManager().ChatLogger);
        foreach (var item in data.AdditionalInfo)
        {
            loaded.AdditionalInfo.Set(item.Key, new JsonSessionAdditionalInfo(item.Value));
        }
        var nextTurn = new Scenario();

        await (await nextTurn.StartAsync(agent, session: loaded)).CompletionTask;

        Assert.IsTrue(nextTurn.RetryContainsFirstRound);
    }

    [TestMethod]
    [DataRow(false, "worker", "initial 1", "follow up 1")]
    [DataRow(false, "newcomer", "follow up 1")]
    [DataRow(true, "worker", "initial 1", "follow up 1")]
    [DataRow(true, "newcomer", "follow up 1")]
    public async Task WhenReopeningMultipleChildrenThenOnlyTheNamedChildHistoryIsUsed(bool thinking, string name, params string[] expected)
    {
        var store = new AgentLib.Logging.Sessions.FileCopilotChatSessionStore(Directory.CreateTempSubdirectory().FullName);
        var id = Guid.NewGuid();
        var started = DateTimeOffset.Now;
        var logger = new CopilotChatManager().ChatLogger;
        var original = new CopilotChatSession(store.CreateStorage(id, started), id, started, logger);
        await using (var agent = new CodingAgent())
        {
            await DelegateAsync(agent, original, "worker", "initial");
            await DelegateAsync(agent, original, "reviewer", "review");
            await store.SaveSessionAsync(original, null);
        }

        var loaded = await ReopenAsync();
        await using (var agent = new CodingAgent())
        {
            var messages = await DelegateAsync(agent, loaded, name, "follow up");
            CollectionAssert.AreEqual(expected, messages);
            await store.SaveSessionAsync(loaded, null);
        }

        var reopened = await ReopenAsync();
        await using var nextAgent = new CodingAgent();
        CollectionAssert.AreEqual(new[] { "review 1", "check 1" }, await DelegateAsync(nextAgent, reopened, "reviewer", "check"));
        CollectionAssert.AreEqual(expected.Append("check 1").ToArray(), await DelegateAsync(nextAgent, reopened, name, "check"));

        async Task<CopilotChatSession> ReopenAsync()
        {
            var data = await store.LoadSessionAsync(id);
            var session = new CopilotChatSession(store.CreateStorage(id, data.StartedTime), id, data.StartedTime, logger);
            foreach (var item in data.AdditionalInfo)
                session.AdditionalInfo.Set(item.Key, new JsonSessionAdditionalInfo(item.Value));
            return session;
        }

        async Task<string[]> DelegateAsync(CodingAgent agent, CopilotChatSession session, string child, string prompt)
        {
            var turn = new Scenario(useThinking: thinking, childTask: prompt);
            await (await turn.StartAsync(agent, session: session, childName: child)).CompletionTask;
            Assert.AreEqual("submitted", turn.ParentResult);
            return turn.FirstChildUserMessages?.Select(message => message.Text).ToArray() ?? [];
        }
    }

    [TestMethod]
    [DataRow(false, "worker", "JsonReaderException")]
    [DataRow(true, "worker", "JsonReaderException")]
    [DataRow(false, "newcomer", "child model unavailable")]
    [DataRow(true, "newcomer", "child model unavailable")]
    public async Task WhenDelegationFailsAfterReopenThenSessionLogContainsCause(bool thinking, string child, string cause)
    {
        var root = Directory.CreateTempSubdirectory();
        var store = new AgentLib.Logging.Sessions.FileCopilotChatSessionStore(root.FullName);
        var id = Guid.NewGuid();
        var started = DateTimeOffset.Now;
        var original = new CopilotChatSession(store.CreateStorage(id, started), id, started, new CopilotChatManager().ChatLogger);
        await using (var agent = new CodingAgent())
        {
            var first = new Scenario(useThinking: thinking);
            await (await first.StartAsync(agent, session: original)).CompletionTask;
            Assert.AreEqual("submitted", first.ParentResult);
            await store.SaveSessionAsync(original, null);
        }

        var data = await store.LoadSessionAsync(id);
        var logger = new AgentLib.Logging.FileCopilotChatLogger(Path.Join(root.FullName, "Logs"));
        var loaded = new CopilotChatSession(store.CreateStorage(id, data.StartedTime), id, data.StartedTime, logger);
        foreach (var item in data.AdditionalInfo)
            loaded.AdditionalInfo.Set(item.Key, new JsonSessionAdditionalInfo(item.Value));
        var index = data.AdditionalInfo.Values.Single(value => value.TryGetProperty("worker", out _));
        using (var stream = loaded.AdditionalInfo.Storage.OpenWrite(index.GetProperty("worker").GetString()!))
            stream.Write("{"u8);
        await using var reopened = new CodingAgent();
        var next = new Scenario(useThinking: thinking, failChild: true);

        await (await next.StartAsync(reopened, session: loaded, childName: child)).CompletionTask;

        Assert.AreNotEqual("submitted", next.ParentResult);
        await logger.DisposeAsync();
        var files = root.GetFiles($"*_{id:N}.log", SearchOption.AllDirectories);
        Assert.HasCount(1, files, $"Tool result: {next.ParentResult}");
        var log = await File.ReadAllTextAsync(files.Single().FullName);
        StringAssert.Contains(log, cause);
        StringAssert.Contains(log, $"AgentName={child}");
        StringAssert.Contains(log, "[CodingSubAgentTools][Invoke]");
        StringAssert.Contains(log, "[CodingAgent][InvokeTool]");
    }

    [TestMethod]
    [DataRow("worker", true)]
    [DataRow("broken", false)]
    public async Task WhenStoredIndexContainsAnObjectThenNamedChildCanRun(string childName, bool retainsHistory)
    {
        var original = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: original)).CompletionTask;
        var index = await original.AdditionalInfo[CodingSessionsKey].SerializeAsync(original.AdditionalInfo.Storage);
        var loaded = new CopilotChatSession(original.AdditionalInfo.Storage);
        loaded.AdditionalInfo.Set(CodingSessionsKey, new JsonSessionAdditionalInfo(System.Text.Json.JsonSerializer.SerializeToElement(new
        {
            broken = new { geometry = new { conversationId = "_agent_local_chat_history" } },
            worker = index.GetProperty("worker"),
        })));
        var nextTurn = new Scenario();

        await (await nextTurn.StartAsync(agent, session: loaded, childName: childName)).CompletionTask;

        Assert.AreEqual(("submitted", retainsHistory), (nextTurn.ParentResult, nextTurn.RetryContainsFirstRound));
    }

    [TestMethod]
    public async Task WhenRestoredChildIsSerializedAgainThenHistoryIsRetained()
    {
        var original = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: original)).CompletionTask;
        var loaded = new CopilotChatSession(original.AdditionalInfo.Storage);
        loaded.AdditionalInfo.Set(CodingSessionsKey,
            new JsonSessionAdditionalInfo(await original.AdditionalInfo[CodingSessionsKey].SerializeAsync(original.AdditionalInfo.Storage)));
        await (await new Scenario().StartAsync(agent, session: loaded)).CompletionTask;

        var state = await loaded.AdditionalInfo[CodingSessionsKey].SerializeAsync(loaded.AdditionalInfo.Storage);
        var restored = await ReadChildAsync(loaded, state);
        restored.TryGetInMemoryChatHistory(out var messages);

        Assert.AreEqual(2, messages!.Count(message => message.Role == ChatRole.User && message.Text == "child task 1"));
    }

    [TestMethod]
    public async Task WhenAnotherNameIsCalledThenChildHistoryIsIndependent()
    {
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: session)).CompletionTask;
        var nextTurn = new Scenario();

        await (await nextTurn.StartAsync(agent, session: session, childName: "other")).CompletionTask;

        Assert.IsFalse(nextTurn.RetryContainsFirstRound);
    }

    [TestMethod]
    public async Task WhenSameNameIsCalledInAnotherParentSessionThenChildHistoryIsIndependent()
    {
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent)).CompletionTask;
        var otherParent = new Scenario();

        await (await otherParent.StartAsync(agent)).CompletionTask;

        Assert.IsFalse(otherParent.RetryContainsFirstRound);
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public async Task WhenNameIsEmptyThenEachCallStartsWithoutChildHistory(string? name)
    {
        var session = new CopilotChatSession(CreateStorage());
        await using var agent = new CodingAgent();
        await (await new Scenario().StartAsync(agent, session: session, childName: name)).CompletionTask;
        var nextTurn = new Scenario();

        await (await nextTurn.StartAsync(agent, session: session, childName: name)).CompletionTask;

        Assert.IsFalse(nextTurn.RetryContainsFirstRound);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> EmptyAsync()
    {
        await Task.CompletedTask;
        yield break;
    }

    private sealed class SessionRecordingToolSource : ICodingWorkspaceToolSource
    {
        public List<CopilotChatSession> Sessions { get; } = [];

        public IReadOnlyList<ToolRegistration> CreateToolRegistrations(CodingRunContext context)
        {
            Sessions.Add(context.Session);
            return [];
        }
    }

    private sealed class Scenario(bool pause = false, bool retry = false, bool fallback = false,
        int delegations = 1, RecordingDispatcher? dispatcher = null, bool listSubAgents = false, bool useThinking = false,
        string childTask = "child task", bool failChild = false)
    {
        public CopilotChatMessage Message { get; } = CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, false);
        public TaskCompletionSource StreamPaused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int ChildRounds { get; private set; }
        public int DedicatedModelCalls { get; private set; }
        public bool RetryContainsFirstRound { get; private set; }
        public string? ParentResult { get; private set; }
        public ChatMessage[]? FirstChildUserMessages { get; private set; }
        public ChatMessage? FirstChildUserMessage => FirstChildUserMessages?.LastOrDefault();
        public ReasoningEffort? ChildReasoningEffort { get; private set; }
        public ReasoningEffort? ParentReasoningEffort { get; private set; }
        private int _parentCalls;

        private string? _childName = "worker";
        private string[]? _imageFilePaths;

        public Task<ICodingAgentRunResult> StartAsync(CodingAgent agent, CancellationToken cancellationToken = default,
            CopilotChatSession? session = null, string? childName = "worker", string? workspacePath = null,
            string[]? imageFilePaths = null, bool configureChildModel = false, string? parentModelId = null,
            ReasoningEffort? reasoningEffort = null, ReasoningEffort? childEffort = null, string? configuredPurpose = null)
        {
            _childName = childName;
            _imageFilePaths = imageFilePaths;
            var endpointManager = new AgentApiEndpointManager();
            var client = new FakeChatClient
            {
                OnGetService = (type, _) => type == typeof(ChatClientMetadata) && parentModelId is not null
                    ? new ChatClientMetadata(defaultModelId: parentModelId)
                    : null,
                OnGetStreamingResponseAsync = (messages, options, ct) =>
                {
                    if (configureChildModel && _parentCalls == 0)
                    {
                        endpointManager.SetModelForPurpose(configuredPurpose ?? (useThinking ? ModelPurposes.Reasoning : CodingModelPurposes.CodeWriting),
                            "Fake", childEffort);
                    }
                    return RespondAsync(messages.ToArray(), options, ct);
                },
            };
            var childClient = new FakeChatClient
            {
                OnGetStreamingResponseAsync = (messages, options, ct) =>
                {
                    DedicatedModelCalls++;
                    return RespondAsync(messages.ToArray(), options, ct);
                },
            };
            endpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider(childClient));
            var toolContext = new CodingToolContext
            {
                Session = session ?? new CopilotChatSession(CreateStorage()) { MainThreadDispatcher = dispatcher },
                WorkspacePath = workspacePath,
                Options = new CodingChatRunOptions
                {
                    EnableAutomaticCompression = false,
                    LanguageTag = "en",
                    ReasoningEffort = reasoningEffort,
                },
            };
            var context = new CodingRunContext(toolContext, client, Message)
            {
                ModelResolver = endpointManager,
            };
            return agent.RunAsync(context, [new TextContent("parent task")], cancellationToken);
        }

        private async IAsyncEnumerable<ChatResponseUpdate> RespondAsync(ChatMessage[] messages, ChatOptions? options,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            bool child = options?.Tools?.OfType<AIFunction>().Any(tool => tool.Name == "ReturnOutputToParent") == true;
            if (!child)
            {
                ParentReasoningEffort = options?.Reasoning?.Effort;
                ParentResult = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().LastOrDefault()?.Result?.ToString();
                if (_parentCalls++ < delegations)
                {
                    var arguments = new Dictionary<string, object?> { ["name"] = _childName, ["prompt"] = $"{childTask} {_parentCalls}" };
                    if (_imageFilePaths is not null)
                    {
                        arguments["imageFilePaths"] = System.Text.Json.JsonSerializer.SerializeToElement(_imageFilePaths);
                    }
                    string toolName = useThinking ? "InvokeThinkingSubAgent" : "InvokeCodingSubAgent";
                    yield return new ChatResponseUpdate(ChatRole.Assistant,
                        [new FunctionCallContent("parent-" + _parentCalls, toolName, arguments)])
                    { FinishReason = ChatFinishReason.ToolCalls };
                }
                else if (listSubAgents && _parentCalls == delegations + 1)
                {
                    yield return Call("list-subagents", "ExecuteCommand", "argv", new[] { "subagent", "list" });
                }
                else
                {
                    yield return new ChatResponseUpdate(ChatRole.Assistant, "parent done");
                }
                yield break;
            }

            if (failChild) throw new InvalidOperationException("child model unavailable");
            FirstChildUserMessages ??= messages.Where(message => message.Role == ChatRole.User).ToArray();
            ChildReasoningEffort = options?.Reasoning?.Effort;
            if (messages.Last().Role == ChatRole.Tool)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, "child done");
                yield break;
            }

            ChildRounds++;
            yield return new ChatResponseUpdate(ChatRole.Assistant,
                [new UsageContent(new UsageDetails { InputTokenCount = 7, OutputTokenCount = 3 })]);
            RetryContainsFirstRound = messages.Any(message => message.Role == ChatRole.Assistant && message.Text.Contains("child text", StringComparison.Ordinal));
            yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextReasoningContent("child reasoning")]);
            yield return new ChatResponseUpdate(ChatRole.Assistant, "child text");
            if (pause)
            {
                StreamPaused.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            if (!fallback && (!retry || ChildRounds == 2))
            {
                yield return Call("submit-" + ChildRounds, "ReturnOutputToParent", "text", "submitted");
            }
        }

        private static ChatResponseUpdate Call(string id, string name, string key, object value) =>
            new(ChatRole.Assistant, [new FunctionCallContent(id, name, new Dictionary<string, object?> { [key] = value })])
            { FinishReason = ChatFinishReason.ToolCalls };
    }

    private sealed class RecordingDispatcher : IMainThreadDispatcher
    {
        private readonly AsyncLocal<bool> _access = new();
        public int InvocationCount { get; private set; }
        public bool CheckAccess() => _access.Value;
        public async Task InvokeAsync(Func<Task> action)
        {
            InvocationCount++;
            await Task.Yield();
            _access.Value = true;
            try { await action(); }
            finally { _access.Value = false; }
        }
        public async Task<T> InvokeAsync<T>(Func<Task<T>> action)
        {
            T? result = default;
            await InvokeAsync(async () => { result = await action(); });
            return result!;
        }
    }
}
