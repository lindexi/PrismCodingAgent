using AgentLib.Logging.Sessions;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Coding.Tools;
using AgentLib.Core.AgentApiManagers.Contexts;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Logging;
using AgentLib.Model;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Services.Chat;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class ChatViewModelTests
{
    private static CopilotChatManager CreateManager() => new();

    private static Task WaitForSelectionAsync(CodingAgentWorkTask task, string model, ReasoningEffort? effort = null)
    {
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        task.InfoChanged += OnChanged;
        return saved.Task.WaitAsync(TimeSpan.FromSeconds(5));

        void OnChanged(object? sender, WorkTaskInfo info)
        {
            if (info.ModelReference != model || info.ReasoningEffort != effort) return;
            task.InfoChanged -= OnChanged;
            saved.TrySetResult();
        }
    }

    private static async Task<CodingAgentApplication> OpenChatAsync(CopilotChatManager manager, ICodingChatRunner? runner = null)
    {
        var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore(), runner);
        await host.WorkTasks.Single().RequireRuntime().Controller.InitializeAsync();
        return host;
    }

    [TestMethod]
    public async Task SpeakPlainlyShouldShowAnErrorNoticeWhenSessionCannotBeLoadedAsync()
    {
        var manager = CreateManager();
        var source = manager.SelectedSession;
        source.Entries.Clear();
        await source.AddMessageAsync(CopilotChatMessage.CreateAssistant("clicked message", isPresetInfo: false));
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var view = new ChatViewModel(host.WorkTasks.Single());
        var item = view.Messages.OfType<MessageItemViewModel>().Single();

        item.SpeakPlainlyCommand.Execute(null);
        await WaitUntilAsync(() => view.Messages.Last() is NoticeItemViewModel);

        var notice = view.Messages.OfType<NoticeItemViewModel>().Single();
        Assert.IsTrue(notice.IsError);
        Assert.HasCount(1, source.Entries);
        Assert.HasCount(2, view.Messages);
    }

    [TestMethod]
    public async Task SnapshotCommandShouldSelectCreatedSessionAsync()
    {
        var manager = CreateManager();
        var source = manager.SelectedSession;
        var message = new CopilotChatMessage(ChatRole.Assistant, "snapshot body");
        await source.AddMessageAsync(message);
        var restored = new CopilotChatSession(CreateManager().SelectedSession.AdditionalInfo.Storage) { WorkspacePath = Path.GetTempPath() };
        var store = new EmptySessionStore { SnapshotSession = restored };
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, store);
        using var model = new ChatViewModel(host.WorkTasks.Single());
        var projection = model.Messages.OfType<MessageItemViewModel>().Single(item => item.Message == message);

        projection.CreateSessionFromSnapshotCommand.Execute(null);
        await WaitUntilAsync(() => model.CurrentSessionId == restored.SessionId);

        Assert.AreEqual(1, store.SnapshotRequestCount);
        Assert.AreSame(restored, manager.SelectedSession);
        Assert.AreEqual((source, message.SessionSnapshotId), store.SnapshotRequest);
        Assert.AreEqual(restored.SessionId, model.CurrentSessionId);
    }

    [TestMethod]
    public async Task SnapshotCommandFailureShouldKeepSourceAndShowLocalizedNoticeAsync()
    {
        var manager = CreateManager();
        var source = manager.SelectedSession;
        var message = new CopilotChatMessage(ChatRole.Assistant, "snapshot body");
        await source.AddMessageAsync(message);
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var model = new ChatViewModel(host.WorkTasks.Single());
        var projection = model.Messages.OfType<MessageItemViewModel>().Single(item => item.Message == message);

        projection.CreateSessionFromSnapshotCommand.Execute(null);
        await WaitUntilAsync(() => source.Entries.OfType<CopilotChatNotice>()
            .Any(notice => notice.Content == Lang.Current.History.OperationFailed));

        Assert.AreSame(source, manager.SelectedSession);
        var notice = source.Entries.OfType<CopilotChatNotice>().Single();
        Assert.AreEqual(Lang.Current.History.OperationFailed, notice.Content);
        Assert.AreEqual(CopilotChatNoticeLevel.Error, notice.Level);
        Assert.IsTrue(projection.CreateSessionFromSnapshotCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task SnapshotFailureWithNoticeSaveFailureShouldShowErrorStatusAsync()
    {
        var manager = CreateManager();
        var message = new CopilotChatMessage(ChatRole.Assistant, "snapshot body");
        await manager.SelectedSession.AddMessageAsync(message);
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager,
            new EmptySessionStore { SaveFailure = new IOException("Storage unavailable.") });
        using var model = new ChatViewModel(host.WorkTasks.Single());
        var projection = model.Messages.OfType<MessageItemViewModel>().Single(item => item.Message == message);

        projection.CreateSessionFromSnapshotCommand.Execute(null);
        await WaitUntilAsync(() => model.StatusText == Lang.Current.History.OperationFailed);

        Assert.AreEqual(Lang.Current.History.OperationFailed, model.StatusText);
    }

    [TestMethod]
    public void SnapshotRequestShouldRaiseEventOnceSynchronously()
    {
        using var item = new MessageItemViewModel(new CopilotChatMessage(ChatRole.Assistant, "snapshot"));
        var requests = new List<(object? Sender, EventArgs Args)>();
        item.CreateSessionFromSnapshotRequested += (sender, args) => requests.Add((sender, args));

        item.CreateSessionFromSnapshotCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { ((object?)item, EventArgs.Empty) }, requests);
    }

    [TestMethod]
    public void SnapshotRequestShouldIgnoreMenuParameter()
    {
        using var item = new MessageItemViewModel(new CopilotChatMessage(ChatRole.Assistant, "snapshot"));
        using var other = new MessageItemViewModel(new CopilotChatMessage(ChatRole.Assistant, "other"));
        object? requested = null;
        item.CreateSessionFromSnapshotRequested += (sender, _) => requested = sender;

        item.CreateSessionFromSnapshotCommand.Execute(other);

        Assert.AreSame(item, requested);
    }

    [TestMethod]
    public async Task RemovedProjectionShouldNotRequestSnapshotAsync()
        => await AssertReleasedProjectionAsync((session, _, message) => session.Entries.Remove(message));

    [TestMethod]
    public async Task ResetProjectionShouldNotRequestSnapshotAsync()
        => await AssertReleasedProjectionAsync((session, _, _) => session.Entries.Clear());

    [TestMethod]
    public async Task DisposedChatShouldNotRequestSnapshotAsync()
        => await AssertReleasedProjectionAsync((_, model, _) => model.Dispose());

    private static async Task AssertReleasedProjectionAsync(Action<CopilotChatSession, ChatViewModel, CopilotChatMessage> release)
    {
        var manager = CreateManager();
        var source = manager.SelectedSession;
        var message = new CopilotChatMessage(ChatRole.Assistant, "snapshot");
        await source.AddMessageAsync(message);
        var store = new EmptySessionStore();
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, store);
        using var model = new ChatViewModel(host.WorkTasks.Single());
        var projection = model.Messages.OfType<MessageItemViewModel>().Single(item => item.Message == message);

        release(source, model, message);
        projection.CreateSessionFromSnapshotCommand.Execute(null);

        Assert.AreEqual(0, store.SnapshotRequestCount);
        Assert.IsFalse(projection.CreateSessionFromSnapshotCommand.CanExecute(null));
    }

    [TestMethod(DisplayName = "用户消息应靠右且 Copilot 消息应靠左")]
    [Timeout(5000)]
    public void MessageProjectionShouldExposeUserAndAssistantAlignment()
    {
        var userMessage = new MessageItemViewModel(new CopilotChatMessage(ChatRole.User, "用户问题"));
        var assistantMessage = new MessageItemViewModel(new CopilotChatMessage(ChatRole.Assistant, "助手回复"));

        Assert.IsTrue(userMessage.IsUserMessage);
        Assert.IsFalse(userMessage.IsAssistantMessage);
        Assert.IsTrue(assistantMessage.IsAssistantMessage);
        Assert.AreEqual("Copilot", assistantMessage.Author);
    }

    [TestMethod(DisplayName = "用户多模态消息投影应保留图片片段")]
    [Timeout(5000)]
    public void UserMultimodalMessageProjectionShouldExposeImageItem()
    {
        IReadOnlyList<AIContent> contents =
        [
            new TextContent("分析图片"),
            new DataContent(new byte[] { 1, 2, 3 }, "image/webp"),
        ];
        using var viewModel = new MessageItemViewModel(CopilotChatMessage.CreateUser(contents));

        Assert.HasCount(2, viewModel.MessageItems);
        CopilotChatImageItem imageItem = Assert.IsInstanceOfType<CopilotChatImageItem>(viewModel.MessageItems[1]);
        Assert.AreEqual("image/webp", imageItem.MimeType);
    }

    [TestMethod(DisplayName = "流式文本和用量更新应刷新消息投影属性")]
    [Timeout(5000)]
    public void StreamingTextAndUsageShouldRefreshProjectionProperties()
    {
        var message = new CopilotChatMessage(ChatRole.Assistant, string.Empty);
        using var viewModel = new MessageItemViewModel(message);
        var changedProperties = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        message.AppendText("流式回复");
        message.AppendUsageDetails(new UsageDetails
        {
            InputTokenCount = 12,
            OutputTokenCount = 8,
            TotalTokenCount = 20,
        });

        Assert.AreEqual("流式回复", viewModel.Content);
        CollectionAssert.Contains(changedProperties, nameof(MessageItemViewModel.Content));
        CollectionAssert.Contains(changedProperties, nameof(MessageItemViewModel.FullContent));
        CollectionAssert.Contains(changedProperties, nameof(MessageItemViewModel.UsageSummaryText));
        Assert.IsTrue(viewModel.HasUsageDetails);
        StringAssert.StartsWith(viewModel.UsageSummaryText, $"{Lang.Format(Lang.Current.Chat.Usage.Current, 20)} {Lang.Format(Lang.Current.Chat.Usage.Total, 20)}");
    }

    [TestMethod(DisplayName = "用量摘要应先显示最后一次用量总计再显示累计用量总计")]
    [Timeout(5000)]
    public void UsageSummaryShouldShowCurrentTotalBeforeAccumulatedTotal()
    {
        var message = new CopilotChatMessage(ChatRole.Assistant, "回复");
        using var viewModel = new MessageItemViewModel(message);
        message.AppendUsageDetails(new UsageDetails { TotalTokenCount = 100 });
        message.AppendUsageDetails(new UsageDetails { TotalTokenCount = 40 });

        StringAssert.StartsWith(viewModel.UsageSummaryText, $"{Lang.Format(Lang.Current.Chat.Usage.Current, 40)} {Lang.Format(Lang.Current.Chat.Usage.Total, 140)}");
    }

    [TestMethod(DisplayName = "复制正文和整条消息应使用不同内容")]
    [Timeout(5000)]
    public void CopyContentAndFullMessageShouldUseExpectedText()
    {
        var message = new CopilotChatMessage(ChatRole.Assistant, "公开正文");
        message.MessageItems.Add(new CopilotChatToolItem("tool-call", "read_file", "path=a.cs", "文件内容"));
        using var viewModel = new MessageItemViewModel(message);

        Assert.AreEqual("公开正文", viewModel.Content);
        StringAssert.Contains(viewModel.FullContent, "工具：read_file");
        StringAssert.Contains(viewModel.FullContent, "文件内容");
    }

    [TestMethod(DisplayName = "会话标题编辑值应初始化为当前会话标题")]
    public async Task EditedSessionTitleShouldStartWithCurrentSessionTitle()
    {
        var manager = CreateManager();
        manager.SelectedSession.SetTitle("当前标题");
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());

        Assert.AreEqual("当前标题", viewModel.EditedSessionTitle);
    }

    [TestMethod(DisplayName = "更新会话标题命令应修改当前会话标题")]
    public async Task UpdateSessionTitleCommandShouldRenameCurrentSession()
    {
        var manager = CreateManager();
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            EditedSessionTitle = "更新后的标题",
        };

        await ((SimpleAsyncCommand)viewModel.UpdateSessionTitleCommand).ExecuteAsync();

        Assert.AreEqual("更新后的标题", manager.SelectedSession.Title);
    }

    [TestMethod]
    public async Task GenerateTitleCommandShouldAutomaticallyUpdateUserSetTitle()
    {
        var manager = CreateManager();
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider(
            [new FakeLanguageModel(new FakeChatClient
            {
                OnGetResponseAsync = (_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
                    new AIContent[] { new FunctionCallContent("title", SessionTitleGenerator.TitleSubmissionToolName,
                        new Dictionary<string, object?> { ["title"] = "Generated preview" }) })))
            })]));
        manager.SelectedSession.SetTitle("Original", TitleSource.UserSet);
        await manager.SelectedSession.AddMessageAsync(new CopilotChatMessage(ChatRole.User, "Current task"));
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());

        await ((SimpleAsyncCommand)viewModel.GenerateSessionTitleCommand).ExecuteAsync();

        Assert.AreEqual(("Generated preview", "Generated preview"), (viewModel.EditedSessionTitle, manager.SelectedSession.Title));
    }

    [TestMethod]
    public async Task GenerateTitleCommandShouldUpdateOriginalSessionAfterSwitchingSession()
    {
        var response = new TaskCompletionSource<ChatResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var manager = CreateManager();
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider(
            [new FakeLanguageModel(new FakeChatClient { OnGetResponseAsync = (_, _, _) => response.Task })]));
        var originalSession = manager.SelectedSession;
        await originalSession.AddMessageAsync(new CopilotChatMessage(ChatRole.User, "Original task"));
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        var task = host.WorkTasks.Single();
        var application = task.RequireRuntime().Controller;
        using var viewModel = new ChatViewModel(task);

        Task pending = ((SimpleAsyncCommand)viewModel.GenerateSessionTitleCommand).ExecuteAsync();
        await application.CreateNewSessionAsync();
        string currentTitle = manager.SelectedSession.Title;
        response.SetResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            new AIContent[] { new FunctionCallContent("title", SessionTitleGenerator.TitleSubmissionToolName,
                new Dictionary<string, object?> { ["title"] = "Generated title" }) })));
        await pending;

        Assert.AreEqual(("Generated title", currentTitle, currentTitle),
            (originalSession.Title, manager.SelectedSession.Title, viewModel.EditedSessionTitle));
        Assert.AreEqual(PrismCodingAgent.CodingShell.Localizations.Lang.Format(
                PrismCodingAgent.CodingShell.Localizations.Lang.Current.Session.TitleUpdated, "Generated title"),
            originalSession.Entries.OfType<CopilotChatNotice>().Single().Content);
        Assert.AreEqual(0, manager.SelectedSession.Entries.OfType<CopilotChatNotice>().Count());
    }

    [TestMethod]
    public async Task GenerateTitleCommandShouldPreventReentry()
    {
        var response = new TaskCompletionSource<ChatResponse>();
        var manager = CreateManager();
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider(
            [new FakeLanguageModel(new FakeChatClient { OnGetResponseAsync = (_, _, _) => response.Task })]));
        await manager.SelectedSession.AddMessageAsync(new CopilotChatMessage(ChatRole.User, "task"));
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());
        var command = (SimpleAsyncCommand)viewModel.GenerateSessionTitleCommand;

        Task pending = command.ExecuteAsync();
        bool canExecuteDuringCall = command.CanExecute(null);
        response.SetResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "unused")));
        await pending;

        Assert.IsFalse(canExecuteDuringCall);
    }

    [TestMethod]
    public async Task GenerateTitleCommandShouldDisplayModelFailure()
    {
        var manager = CreateManager();
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider(
            [new FakeLanguageModel(new FakeChatClient
            {
                OnGetResponseAsync = (_, _, _) => throw new HttpRequestException("Title service unavailable")
            })]));
        await manager.SelectedSession.AddMessageAsync(new CopilotChatMessage(ChatRole.User, "task"));
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());

        await ((SimpleAsyncCommand)viewModel.GenerateSessionTitleCommand).ExecuteAsync();

        Assert.AreEqual(Lang.Format(Lang.Current.Session.TitleGenerationFailed, "Title service unavailable"), viewModel.StatusText);
    }

    [TestMethod(DisplayName = "切换会话后旧消息集合不应继续更新当前界面")]
    [Timeout(5000)]
    public async Task SwitchingSessionShouldUnsubscribePreviousMessageCollection()
    {
        var manager = CreateManager();
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        var task = host.WorkTasks.Single();
        await task.RequireRuntime().Controller.InitializeAsync();
        CopilotChatSession previousSession = manager.SelectedSession;
        await previousSession.AddMessageAsync(new CopilotChatMessage(ChatRole.User, "旧会话问题"));
        using var viewModel = new ChatViewModel(task);

        manager.CreateNewSession();
        int currentMessageCount = viewModel.Messages.Count;
        await previousSession.AddMessageAsync(new CopilotChatMessage(ChatRole.Assistant, "旧会话迟到更新"));

        Assert.AreEqual(manager.SelectedSession.SessionId, viewModel.CurrentSessionId);
        Assert.HasCount(currentMessageCount, viewModel.Messages);
    }

    [TestMethod(DisplayName = "切换模型应立即生效并保存到当前工作项")]
    [Timeout(5000)]
    public async Task SelectingModelShouldUpdatePrimaryModelAndPersistSelection()
    {
        var manager = CreateManager();
        var firstModel = new FakeLanguageModel(new FakeChatClient())
        {
            ModelDefinition = new ModelDefinition { Provider = "fake", ModelId = "first", ModelName = "First" },
        };
        var secondModel = new FakeLanguageModel(new FakeChatClient())
        {
            ModelDefinition = new ModelDefinition { Provider = "fake", ModelId = "second", ModelName = "Second" },
        };
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(
            new FakeLanguageModelProvider([firstModel, secondModel]));
        manager.AgentApiEndpointManager.PrimaryModel = firstModel;
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        var task = host.WorkTasks.Single();
        using var viewModel = new ChatViewModel(task);

        var saved = WaitForSelectionAsync(task, "fake/Second");
        viewModel.SelectedModel = viewModel.AvailableModels[1];
        await saved;
        Assert.AreEqual("fake/Second", task.Info.ModelReference);
        Assert.AreEqual("fake/Second", (await new WorkTaskStore(host.Paths).LoadAsync()).Single().ModelReference);

        Assert.AreSame(secondModel, manager.AgentApiEndpointManager.PrimaryModel);
        Assert.AreEqual("当前模型：fake/Second", viewModel.StatusText);
    }

    [TestMethod(DisplayName = "刷新模型列表时应保留仍然存在的当前模型")]
    public async Task RefreshAvailableModelsShouldKeepExistingSelection()
    {
        var manager = CreateManagerWithModels("First", "Second");
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        var task = host.WorkTasks.Single();
        using var viewModel = new ChatViewModel(task);
        await task.SelectModelAsync("fake/Second");

        task.RequireRuntime().ApplyModelConfiguration(CreateModelConfiguration("First", "Second", "First"));
        task.RequireRuntime().NotifyModelsChanged();

        Assert.AreEqual("fake/Second", viewModel.SelectedModel?.DisplayName);
        Assert.AreEqual("Second", manager.AgentApiEndpointManager.PrimaryModel.ModelDefinition.ModelName);
    }

    [TestMethod(DisplayName = "刷新模型列表时当前模型已删除应回退到配置首选模型")]
    public async Task RefreshAvailableModelsShouldFallBackToConfiguredPrimaryModel()
    {
        var manager = CreateManagerWithModels("First", "Second");
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        var task = host.WorkTasks.Single();
        using var viewModel = new ChatViewModel(task);
        await task.SelectModelAsync("fake/Second");

        task.RequireRuntime().ApplyModelConfiguration(CreateModelConfiguration("First", "Third", "Third"));
        task.RequireRuntime().NotifyModelsChanged();

        Assert.AreEqual("fake/Third", viewModel.SelectedModel?.DisplayName);
        Assert.AreEqual("Third", manager.AgentApiEndpointManager.PrimaryModel.ModelDefinition.ModelName);
    }

    [TestMethod(DisplayName = "审批入口应复用聊天管理器完成决策")]
    [Timeout(5000)]
    public async Task ApprovalActionsShouldDelegateToChatManager()
    {
        await using var host = await WorkTaskTestHost.OpenAsync("approval");
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());
        var approvedItem = new CopilotChatApprovalToolItem("approved", "write_file", "path=a.cs");
        var rejectedItem = new CopilotChatApprovalToolItem("rejected", "delete_file", "path=b.cs");

        viewModel.ApproveTool(approvedItem);
        viewModel.RejectTool(rejectedItem);

        Assert.AreEqual(CopilotToolApprovalState.Approved, approvedItem.ApprovalState);
        Assert.AreEqual(CopilotToolApprovalState.Rejected, rejectedItem.ApprovalState);
    }

    [TestMethod(DisplayName = "空闲时停止 LSP 命令应可用并处理无活动服务")]
    public async Task StopLanguageServerCommandWhenIdleShouldHandleMissingService()
    {
        await using var host = await WorkTaskTestHost.OpenAsync("LSP");
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());

        Assert.IsTrue(viewModel.StopLanguageServerCommand.CanExecute(null));
        viewModel.StopLanguageServerCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.StatusText == "当前没有正在运行的 LSP 服务");

        Assert.IsInstanceOfType<NoticeItemViewModel>(viewModel.Messages[^1]);
    }

    [TestMethod(DisplayName = "输入有效消息时发送命令应运行并清空输入")]
    [Timeout(5000)]
    public async Task SendCommandShouldRunAndClearInput()
    {
        var manager = CreateManager();
        var runner = new ImmediateRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "检查代码",
        };

        viewModel.SendCommand.Execute(null);
        await runner.Completed.Task;

        Assert.AreEqual(string.Empty, viewModel.InputText);
        Assert.AreEqual(1, runner.RunCount);
    }

    [TestMethod]
    public async Task SendingExplicitContentShouldPreserveTheDesktopDraft()
    {
        var manager = CreateManager();
        var runner = new ImmediateRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var model = new ChatViewModel(host.WorkTasks.Single()) { InputText = "desktop draft" };
        AIContent[] content = [new TextContent("request"), new DataContent(new byte[] { 1, 2, 3 }, "image/png")];

        await model.SendMessageAsync(content);

        Assert.AreEqual("desktop draft", model.InputText);
        CollectionAssert.AreEqual(content, runner.ObservedContents?.ToArray());
    }

    [TestMethod]
    [Timeout(5000)]
    public async Task SendingMessageShouldNotifyBeforeRunnerStarts()
    {
        var manager = CreateManager();
        var runner = new ImmediateRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var model = new ChatViewModel(host.WorkTasks.Single()) { InputText = "question" };
        var runCountsAtNotification = new List<int>();
        model.MessageSending += (_, _) => runCountsAtNotification.Add(runner.RunCount);

        model.SendCommand.Execute(null);
        await runner.Completed.Task;

        CollectionAssert.AreEqual(new[] { 0 }, runCountsAtNotification);
    }

    [TestMethod]
    public async Task EmptyInputShouldNotNotifyMessageSending()
    {
        await using var host = await WorkTaskTestHost.OpenAsync("empty");
        using var model = new ChatViewModel(host.WorkTasks.Single());
        int notifications = 0;
        model.MessageSending += (_, _) => notifications++;

        model.SendCommand.Execute(null);

        Assert.AreEqual(0, notifications);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow(true, "latest draft", 2)]
    [DataRow(true, "", 1)]
    [DataRow(false, "latest draft", 1)]
    public async Task AppendShouldSendOnlyTheLatestNonEmptyDraftWhenStillSelected(bool keepPending, string draft, int expectedRuns)
    {
        var manager = CreateManager();
        var runner = new CompletingRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single()) { InputText = "first" };
        Task sending = ((SimpleAsyncCommand)viewModel.SendCommand).ExecuteAsync();
        await runner.Started.Task;
        viewModel.InputText = "initial draft";

        viewModel.IsAppendPending = true;
        Assert.AreEqual("等待追加中", viewModel.AppendButtonText);
        Assert.AreEqual("initial draft", viewModel.InputText);
        viewModel.InputText = draft;
        viewModel.IsAppendPending = keepPending;
        runner.Complete();
        await sending;

        Assert.AreEqual(expectedRuns, runner.RunCount);
        Assert.AreEqual(expectedRuns == 2 ? draft : "first", runner.ObservedContents!.OfType<TextContent>().Single().Text);
        Assert.AreEqual(expectedRuns == 2 ? string.Empty : draft, viewModel.InputText);
        Assert.AreEqual("追加", viewModel.AppendButtonText);
    }

    [TestMethod(DisplayName = "运行期间插话应显示提交反馈并保持发送入口可用")]
    [Timeout(5000)]
    public async Task InterruptionShouldShowSubmissionFeedbackAndKeepSendAvailable()
    {
        var manager = CreateManager();
        var runner = new CancelableRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "开始长任务",
        };
        Task sending = ((SimpleAsyncCommand)viewModel.SendCommand).ExecuteAsync();
        await runner.Started.Task;
        viewModel.IsResponsesApiEnabled = true;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.WorkTasks.Single().SendMessageAsync([new TextContent("busy")]));
        viewModel.InputText = "改为优先修复测试";
        viewModel.IsAppendPending = true;

        Assert.AreEqual("插话", viewModel.SendButtonText);
        Assert.IsFalse(viewModel.StopLanguageServerCommand.CanExecute(null));
        Assert.IsTrue(viewModel.SendCommand.CanExecute(null));
        viewModel.SendCommand.Execute(null);
        await runner.Injected.Task;
        await WaitUntilAsync(() => viewModel.StatusText == "插话已提交，等待 Agent 处理");

        Assert.AreEqual(string.Empty, viewModel.InputText);
        Assert.AreEqual("改为优先修复测试", runner.InjectedText);
        Assert.IsTrue(viewModel.IsAppendPending);
        viewModel.InputText = "keep this draft";
        viewModel.StopCommand.Execute(null);
        await runner.Canceled.Task;
        await sending;

        Assert.IsFalse(viewModel.IsAppendPending);
        Assert.AreEqual("keep this draft", viewModel.InputText);
    }

    [TestMethod(DisplayName = "循环迭代运行期间插话不应启动独立循环")]
    [Timeout(5000)]
    public async Task InterruptionDuringLoopIterationShouldUseActiveRun()
    {
        var manager = CreateManager();
        var runner = new CancelableRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        var task = host.WorkTasks.Single();
        var application = task.RequireRuntime().Controller;
        using var viewModel = new ChatViewModel(task)
        {
            InputText = "开始循环任务",
            LoopOptions = { IsEnabled = true },
        };
        viewModel.SendCommand.Execute(null);
        await runner.Started.Task;
        viewModel.InputText = "只处理这条插话";

        viewModel.SendCommand.Execute(null);
        await runner.Injected.Task;
        await WaitUntilAsync(() => viewModel.StatusText == "插话已提交，等待 Agent 处理");

        Assert.AreEqual("只处理这条插话", runner.InjectedText);
        viewModel.LoopOptions.IsEnabled = false;
        viewModel.StopCommand.Execute(null);
        await runner.Canceled.Task;
        await application.StopAndWaitAsync();
    }

    [TestMethod(DisplayName = "循环迭代应使用自动压缩复选框状态")]
    [Timeout(5000)]
    public async Task LoopIterationShouldUseAutomaticCompressionOption()
    {
        var manager = CreateManager();
        var runner = new CompletingRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "继续处理",
            LoopOptions = { IsEnabled = true, MaximumIterations = 1 },
            RunOptions = { EnableAutomaticCompression = false },
        };

        viewModel.SendCommand.Execute(null);
        await runner.Started.Task;
        viewModel.LoopOptions.IsEnabled = false;
        runner.Complete();
        await WaitUntilAsync(() => !viewModel.IsRunning);

        Assert.IsFalse(runner.ObservedAutomaticCompressionEnabled);
    }

    [TestMethod(DisplayName = "循环迭代取消勾选应等待当前轮完成后退出")]
    [Timeout(5000)]
    public async Task LoopIterationShouldFinishCurrentRunWhenOptionIsCleared()
    {
        var manager = CreateManager();
        var runner = new CompletingRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "继续处理交接文档",
            LoopOptions = { IsEnabled = true, MaximumIterations = 1 },
        };

        viewModel.SendCommand.Execute(null);
        await runner.Started.Task;

        Assert.IsTrue(viewModel.LoopOptions.IsEnabled);
        viewModel.LoopOptions.IsEnabled = false;
        Assert.IsFalse(runner.CancellationToken.IsCancellationRequested);
        runner.Complete();
        await WaitUntilAsync(() => !viewModel.IsRunning);

        Assert.AreEqual(1, runner.RunCount);
        Assert.AreEqual("继续处理交接文档", Assert.IsInstanceOfType<TextContent>(runner.ObservedContents![0]).Text);
    }

    [TestMethod(DisplayName = "循环迭代模式应要求输入固定文本")]
    [Timeout(5000)]
    public async Task LoopIterationShouldRequireTextPrompt()
    {
        await using var host = await WorkTaskTestHost.OpenAsync("loop");
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());
        Assert.IsTrue(viewModel.TryAddImageAttachment("sample.png", new byte[] { 1, 2, 3 }));

        viewModel.LoopOptions.IsEnabled = true;

        Assert.IsFalse(viewModel.SendCommand.CanExecute(null));
    }

    [TestMethod(DisplayName = "仅附加图片时发送命令应可用并清空附件")]
    [Timeout(5000)]
    public async Task ImageOnlyMessageShouldSendAndClearAttachments()
    {
        var manager = CreateManager();
        var runner = new ImmediateRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());
        Assert.IsTrue(viewModel.TryAddImageAttachment("sample.png", new byte[] { 1, 2, 3 }));

        viewModel.SendCommand.Execute(null);
        await runner.Completed.Task;

        Assert.IsFalse(viewModel.SendCommand.CanExecute(null));
        Assert.IsEmpty(viewModel.PendingImages);
        IReadOnlyList<AIContent> observedContents = runner.ObservedContents!;
        Assert.HasCount(1, observedContents);
        DataContent imageContent = Assert.IsInstanceOfType<DataContent>(observedContents[0]);
        Assert.AreEqual("image/png", imageContent.MediaType);
    }

    [TestMethod(DisplayName = "不支持扩展名的图片不应加入附件集合")]
    [Timeout(5000)]
    public void UnsupportedImageExtensionShouldNotBeAdded()
    {
        using var viewModel = new ChatViewModel();

        bool added = viewModel.TryAddImageAttachment("sample.svg", new byte[] { 1, 2, 3 });

        Assert.AreEqual((false, 0), (added, viewModel.PendingImages.Count));
    }

    [TestMethod(DisplayName = "发送失败应在聊天列表中显示系统消息")]
    [Timeout(5000)]
    public async Task SendFailureShouldAppendSystemMessage()
    {
        var manager = CreateManager();
        var runner = new FailingRunner(new InvalidOperationException("模型失败"));
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "触发异常",
        };

        viewModel.SendCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Messages[^1].Content == "运行失败：模型失败");

        var failureMessage = (NoticeItemViewModel)viewModel.Messages[^1];
        Assert.AreEqual(CopilotChatNoticeLevel.Error, failureMessage.Notice.Level);
    }

    [TestMethod(DisplayName = "活动运行时停止命令应可用并触发取消")]
    [Timeout(5000)]
    public async Task StopCommandShouldCancelActiveRun()
    {
        var manager = CreateManager();
        var runner = new CancelableRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        var task = host.WorkTasks.Single();
        var application = task.RequireRuntime().Controller;
        using var viewModel = new ChatViewModel(task)
        {
            InputText = "长任务",
        };
        viewModel.SendCommand.Execute(null);
        await runner.Started.Task;

        Assert.IsTrue(viewModel.IsRunning);
        Assert.IsTrue(viewModel.StopCommand.CanExecute(null));
        viewModel.StopCommand.Execute(null);
        await runner.Canceled.Task;
        await application.StopAndWaitAsync();
        await WaitUntilAsync(() => viewModel.Messages[^1].Content == Lang.Current.Chat.Stopped);

        Assert.IsTrue(runner.CancellationToken.IsCancellationRequested);
        Assert.AreEqual(CopilotChatNoticeLevel.Information, ((NoticeItemViewModel)viewModel.Messages[^1]).Notice.Level);
    }

    [TestMethod(DisplayName = "后台创建代理会话时应由完整应用操作刷新命令状态")]
    [Timeout(5000)]
    public async Task BackgroundAgentSessionChangeShouldWaitForApplicationStateNotification()
    {
        var chatClient = new FakeChatClient();
        CopilotChatManager manager = CreateChatManager(chatClient);
        IManualSendMessageContext context = await manager.CreateManualSendMessageContextAsync();
        AgentSession agentSession = await context.GetAgentSessionAsync();
        manager.SelectedSession.SetAgentSession(null);
        var runner = new ImmediateRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "刷新命令状态",
        };
        int notificationCount = 0;
        viewModel.CompressConversationCommand.CanExecuteChanged += (_, _) => notificationCount++;

        await Task.Run(() => manager.SelectedSession.SetAgentSession(agentSession));
        int countAfterAgentSessionChanged = notificationCount;
        viewModel.SendCommand.Execute(null);
        await runner.Completed.Task;
        await WaitUntilAsync(() => viewModel.CompressConversationCommand.CanExecute(null));

        Assert.AreEqual(
            (0, true, true),
            (countAfterAgentSessionChanged, notificationCount > 0, viewModel.CompressConversationCommand.CanExecute(null)));
    }

    [TestMethod(DisplayName = "压缩命令应立即显示用户消息并在压缩完成后显示完成消息")]
    [Timeout(5000)]
    public async Task CompressConversationCommandShouldShowUserMessageBeforeCompressionCompletes()
    {
        var compressionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCompression = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        const string summaryText = "压缩后的编程对话摘要";
        var chatClient = new FakeChatClient
        {
            OnGetResponseAsync = async (_, _, cancellationToken) =>
            {
                compressionStarted.TrySetResult();
                await releaseCompression.Task.WaitAsync(cancellationToken);
                return new ChatResponse([new ChatMessage(ChatRole.Assistant, summaryText)]);
            },
        };
        CopilotChatManager manager = CreateChatManager(chatClient);
        IManualSendMessageContext context = await manager.CreateManualSendMessageContextAsync();
        AgentSession agentSession = await context.GetAgentSessionAsync();
        agentSession.SetInMemoryChatHistory(
        [
            new ChatMessage(ChatRole.System, "系统提示"),
            new ChatMessage(ChatRole.User, "用户问题"),
            new ChatMessage(ChatRole.Assistant, "助手回答"),
        ]);
        await using var host = await OpenChatAsync(manager);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());

        Assert.IsTrue(viewModel.CompressConversationCommand.CanExecute(null));
        viewModel.CompressConversationCommand.Execute(null);
        await compressionStarted.Task;

        Assert.IsTrue(viewModel.IsCompressing);
        Assert.AreEqual("总结对话", viewModel.Messages[^2].Content);
        Assert.IsTrue(((MessageItemViewModel)viewModel.Messages[^2]).IsUserMessage);
        Assert.AreEqual("压缩中...", viewModel.Messages[^1].Content);
        Assert.IsTrue(((MessageItemViewModel)viewModel.Messages[^1]).IsAssistantMessage);
        var compressionMessage = (MessageItemViewModel)viewModel.Messages[^1];
        Assert.IsFalse(viewModel.Messages.Any(message => message.Content.Contains(summaryText, StringComparison.Ordinal)));

        releaseCompression.TrySetResult();
        await WaitUntilAsync(() => compressionMessage.Content.Contains(summaryText, StringComparison.Ordinal));
        await WaitUntilAsync(() => viewModel.Messages[^1].Content == Lang.Current.Chat.Compression.Completed);

        Assert.IsTrue(agentSession.TryGetInMemoryChatHistory(out List<ChatMessage>? compressedMessages));
        Assert.IsTrue(compressedMessages.Any(message => message.Text.Contains(summaryText, StringComparison.Ordinal)));
        Assert.AreEqual(summaryText, compressionMessage.Content);
        Assert.IsInstanceOfType<NoticeItemViewModel>(viewModel.Messages[^1]);
    }

    [TestMethod]
    public async Task FailedCompressionShouldRestoreCommandsAndShowErrorAsync()
    {
        const string error = "Controlled compaction failure.";
        var compressionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCompression = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chatClient = new FakeChatClient
        {
            OnGetResponseAsync = async (_, _, cancellationToken) =>
            {
                compressionStarted.TrySetResult();
                await releaseCompression.Task.WaitAsync(cancellationToken);
                throw new InvalidOperationException(error);
            },
        };
        CopilotChatManager manager = CreateChatManager(chatClient);
        IManualSendMessageContext context = await manager.CreateManualSendMessageContextAsync();
        AgentSession agentSession = await context.GetAgentSessionAsync();
        agentSession.SetInMemoryChatHistory(
        [
            new ChatMessage(ChatRole.User, "Question"),
            new ChatMessage(ChatRole.Assistant, "Answer"),
        ]);
        await using var host = await OpenChatAsync(manager);
        using var viewModel = new ChatViewModel(host.WorkTasks.Single());
        var compress = (SimpleAsyncCommand)viewModel.CompressConversationCommand;
        var stopLsp = viewModel.StopLanguageServerCommand;

        Assert.IsTrue(compress.CanExecute(null));
        Task compression = compress.ExecuteAsync();
        try
        {
            await compressionStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.IsTrue(viewModel.IsCompressing);
            Assert.AreEqual((false, false), (compress.CanExecute(null), stopLsp.CanExecute(null)));
            Assert.AreEqual((string)Lang.Current.Chat.Compression.InProgress, viewModel.StatusText);
        }
        finally
        {
            releaseCompression.TrySetResult();
            await compression.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.AreEqual((true, true), (compress.CanExecute(null), stopLsp.CanExecute(null)));
        Assert.AreEqual(Lang.Format(Lang.Current.Chat.Compression.Failed, error), viewModel.StatusText);
    }

    [TestMethod(DisplayName = "应用工作路径命令应提交输入并刷新状态")]
    [Timeout(5000)]
    public async Task ApplyWorkspaceCommandShouldCommitInputAndRefreshStatus()
    {
        string workspacePath = CreateTestDirectory();
        await using var host = await WorkTaskTestHost.OpenAsync("workspace");
        using var viewModel = new ChatViewModel(host.WorkTasks.Single()) { WorkspaceInput = workspacePath };

        await ((SimpleAsyncCommand)viewModel.ApplyWorkspaceCommand).ExecuteAsync();

        Assert.AreEqual(Path.GetFullPath(workspacePath), viewModel.NextRunWorkspacePath);
        Assert.AreEqual($"工作路径：{Path.GetFullPath(workspacePath)}", viewModel.WorkspaceStatusText);
        Assert.IsTrue(viewModel.CanApplyWorkspace);
    }

    [TestMethod]
    public async Task ChangingWorkspaceShouldUseTheSuppliedPathInsteadOfTheDraft()
    {
        string workspacePath = CreateTestDirectory();
        await using var host = await WorkTaskTestHost.OpenAsync("workspace");
        using var model = new ChatViewModel(host.WorkTasks.Single()) { WorkspaceInput = "draft" };

        await model.ChangeWorkspaceAsync(workspacePath);
        Assert.AreEqual(Path.GetFullPath(workspacePath), (await new WorkTaskStore(host.Paths).LoadAsync()).Single().WorkspacePath);

        Assert.AreEqual(Path.GetFullPath(workspacePath), model.NextRunWorkspacePath);
    }

    [TestMethod(DisplayName = "工作路径失败应在聊天列表中显示系统消息")]
    [Timeout(5000)]
    public async Task WorkspaceFailureShouldAppendSystemMessage()
    {
        string missingPath = Path.Join(Path.GetTempPath(), $"CodingChatRoom.MissingWorkspace.{Guid.NewGuid():N}");
        await using var host = await WorkTaskTestHost.OpenAsync("workspace");
        using var viewModel = new ChatViewModel(host.WorkTasks.Single()) { WorkspaceInput = missingPath };

        viewModel.ApplyWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Messages[^1].Content.StartsWith("工作路径切换失败：", StringComparison.Ordinal));

        Assert.IsInstanceOfType<NoticeItemViewModel>(viewModel.Messages[^1]);
    }

    private static string CreateTestDirectory()
    {
        string path = Path.Join(Path.GetTempPath(), $"CodingChatRoom.ViewModelWorkspace.{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static CopilotChatManager CreateManagerWithModels(params string[] modelNames)
    {
        var manager = CreateManager();
        var models = modelNames.Select(modelName => new FakeLanguageModel(new FakeChatClient())
        {
            ModelDefinition = new ModelDefinition
            {
                Provider = "fake",
                ModelId = modelName,
                ModelName = modelName,
            },
        }).ToArray();
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider(models));
        manager.AgentApiEndpointManager.PrimaryModel = models[0];
        return manager;
    }

    private static AgentApiManagerConfiguration CreateModelConfiguration(
        string firstModel,
        string secondModel,
        string primaryModel)
        => new()
        {
            PrimaryModel = $"fake/{primaryModel}",
            OpenAIConfigurationList =
            [
                new OpenAIProtocolLanguageModelConfiguration("https://example.com", "key")
                {
                    ModelDefinitions =
                    [
                        new ModelDefinition { Provider = "fake", ModelName = firstModel, ModelId = firstModel },
                        new ModelDefinition { Provider = "fake", ModelName = secondModel, ModelId = secondModel },
                    ],
                },
            ],
        };

    [TestMethod]
    [Timeout(15000)]
    public async Task LimitingLoopDuringSecondRunShouldRefreshUiWithoutFinalCompression()
    {
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCompressionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCompression = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int runCount = 0;
        int compressionCount = 0;
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (_, _, ct) => RespondAsync(ct),
            OnGetResponseAsync = async (_, _, ct) =>
            {
                if (Interlocked.Increment(ref compressionCount) == 2)
                {
                    secondCompressionStarted.TrySetResult();
                    await releaseCompression.Task.WaitAsync(ct);
                }
                return new ChatResponse([new ChatMessage(ChatRole.Assistant, "Coding task summary")]);
            },
        };
        var manager = CreateChatManager(client);
        await using var host = await OpenChatAsync(manager);
        var task = host.WorkTasks.Single();
        var controller = task.RequireRuntime().Controller;
        using var sessions = new SessionListViewModel(controller);
        await ((SimpleAsyncCommand)sessions.CreateNewSessionCommand).ExecuteAsync();
        using var chat = new ChatViewModel(task)
        {
            IsResponsesApiEnabled = false,
            RunOptions = { EnableAutomaticCompression = true },
            LoopOptions = { IsEnabled = true, MaximumIterations = 3 },
            InputText = "Continue the coding task",
        };
        bool observedRunning = chat.IsRunning;
        string observedButtonText = chat.SendButtonText;
        chat.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ChatViewModel.IsRunning)) observedRunning = chat.IsRunning;
            if (args.PropertyName == nameof(ChatViewModel.SendButtonText)) observedButtonText = chat.SendButtonText;
        };
        bool notifiedNewSession = sessions.CreateNewSessionCommand.CanExecute(null);
        sessions.CreateNewSessionCommand.CanExecuteChanged += (_, _) =>
            notifiedNewSession = sessions.CreateNewSessionCommand.CanExecute(null);
        Task sending = ((SimpleAsyncCommand)chat.SendCommand).ExecuteAsync();
        try
        {
            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            chat.LoopOptions.IsEnabled = false;
            chat.LoopOptions.MaximumIterations = 2;
            releaseSecond.TrySetResult();
            await sending.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(1, compressionCount);
            Console.WriteLine($"Runs={runCount}, compressions={compressionCount}, loop={controller.IsLoopActive}, running={chat.IsRunning}, notifiedRunning={observedRunning}, button={chat.SendButtonText}, notifiedButton={observedButtonText}, newSession={sessions.CreateNewSessionCommand.CanExecute(null)}, notifiedNewSession={notifiedNewSession}, stop={chat.StopCommand.CanExecute(null)}");
            Assert.IsTrue(!observedRunning && observedButtonText == "发送"
                && sessions.CreateNewSessionCommand.CanExecute(null) && !chat.StopCommand.CanExecute(null),
                $"Actual running={chat.IsRunning}, notified running={observedRunning}, actual button={chat.SendButtonText}, notified button={observedButtonText}, newSession={sessions.CreateNewSessionCommand.CanExecute(null)}");
        }
        finally
        {
            releaseSecond.TrySetResult();
            releaseCompression.TrySetResult();
            controller.StopActiveRun();
            await sending.WaitAsync(TimeSpan.FromSeconds(5));
        }

        async IAsyncEnumerable<ChatResponseUpdate> RespondAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            if (Interlocked.Increment(ref runCount) == 2)
            {
                secondStarted.TrySetResult();
                await releaseSecond.Task.WaitAsync(ct);
            }
            yield return new ChatResponseUpdate(ChatRole.Assistant, "Task iteration done");
        }
    }

    private static CopilotChatManager CreateChatManager(FakeChatClient chatClient)
    {
        var manager = CreateManager();
        var model = new FakeLanguageModel(chatClient)
        {
            ModelDefinition = new ModelDefinition
            {
                Provider = "fake",
                ModelId = "fake",
                ModelName = "Fake",
            },
        };
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider([model]));
        return manager;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        while (!condition())
        {
            await Task.Delay(10, cancellationTokenSource.Token);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AllSendersShouldUseTheActiveWorkTaskConfiguration(bool useResponses)
    {
        var manager = CreateManagerWithModels("First", "Second");
        var coding = new SettingsRunner(manager);
        var responses = new SettingsRunner(manager);
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore(), coding,
            responsesRunner: responses);
        var task = host.WorkTasks.Single();
        var mcp = new ShellMcpTools(host, null);
        using var chat = new ChatViewModel(task) { IsResponsesApiEnabled = useResponses, InputText = "draft" };
        await chat.ChangeWorkspaceAsync(host.Paths.RootDirectory);
        var selectionSaved = WaitForSelectionAsync(task, "fake/Second", ReasoningEffort.High);
        chat.SelectedModel = chat.AvailableModels[1];
        chat.SelectedModel = chat.AvailableModels[0];
        chat.SelectedModel = chat.AvailableModels[1];
        chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.Last();

        await chat.SendMessageAsync([new TextContent("UI")]);
        await mcp.SendWorkTaskMessageAsync(task.Id, CancellationToken.None, "MCP");
        await ((ICodingAgentWorkTask)task).SendMessageAsync([new TextContent("contract")]);
        await selectionSaved;

        var runner = useResponses ? responses : coding;
        var expected = ("Second", (ReasoningEffort?)ReasoningEffort.High, chat.NextRunWorkspacePath);
        CollectionAssert.AreEqual(new[] { expected, expected, expected }, runner.Requests);
        Assert.IsEmpty((useResponses ? coding : responses).Requests);
        Assert.AreEqual("draft", chat.InputText);
        var snapshot = await mcp.GetWorkTaskAsync(task.Id, CancellationToken.None);
        Assert.AreEqual(("fake/Second", "high"), (snapshot.Model, snapshot.ReasoningEffort));
        var saved = (await new WorkTaskStore(host.Paths).LoadAsync()).Single();
        Assert.AreEqual(task.Info, saved);
        Assert.AreEqual(("fake/Second", (ReasoningEffort?)ReasoningEffort.High), (saved.ModelReference, saved.ReasoningEffort));
    }

    [TestMethod]
    public async Task ImmediateSendShouldReachSelectedClientWithLatestReasoningEffort()
    {
        var efforts = new List<ReasoningEffort?>();
        var manager = CreateManagerWithModels("First");
        var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (_, options, _) =>
            {
                efforts.Add(options?.Reasoning?.Effort);
                return ReplyAsync();
            },
        };
        var model = new FakeLanguageModel(client)
        {
            ModelDefinition = new ModelDefinition { Provider = "fake", ModelName = "Second", ModelId = "second" },
        };
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider([model]));
        await using var host = await OpenChatAsync(manager);
        using var chat = new ChatViewModel(host.WorkTasks.Single());
        chat.SelectedModel = chat.AvailableModels.Single(option => option.DisplayName == "fake/Second");
        chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.Last();
        await chat.SendMessageAsync([new TextContent("test")]);
        CollectionAssert.AreEqual(new ReasoningEffort?[] { ReasoningEffort.High }, efforts);

        static async IAsyncEnumerable<ChatResponseUpdate> ReplyAsync()
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "done");
        }
    }

    [TestMethod]
    public async Task ClosingImmediatelyAfterSelectionShouldRestoreBothChoices()
    {
        var paths = CodingChatRoomPaths.Create(Directory.CreateTempSubdirectory().FullName);
        await using (var host = await WorkTaskTestHost.OpenAsync(paths))
        {
            await host.SaveSettingsAsync(CreateModelConfiguration("First", "Second", "First"), new());
            using var chat = new ChatViewModel(host.WorkTasks.Single());
            chat.SelectedModel = chat.AvailableModels.Single(option => option.DisplayName == "fake/Second");
            chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.Last();
        }

        await using var reopened = await WorkTaskTestHost.OpenAsync(paths);
        using var restored = new ChatViewModel(reopened.WorkTasks.Single());
        Assert.AreEqual("fake/Second", restored.SelectedModel?.DisplayName);
        Assert.AreEqual(ReasoningEffort.High, restored.SelectedReasoningEffort?.Value);
    }

    [TestMethod]
    public async Task LoopAndCompressionShouldFollowTheSelectedProtocol()
    {
        var manager = CreateManager();
        var coding = new SettingsRunner(manager);
        var responses = new SettingsRunner(manager);
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore(), coding,
            responsesRunner: responses);
        using var chat = new ChatViewModel(host.WorkTasks.Single())
        {
            IsResponsesApiEnabled = true,
            InputText = "loop",
            LoopOptions = { IsEnabled = true, MaximumIterations = 1 },
        };
        await ((SimpleAsyncCommand)chat.SendCommand).ExecuteAsync();
        await ((SimpleAsyncCommand)chat.CompressConversationCommand).ExecuteAsync();
        Assert.AreSame(chat.RunOptions, responses.Options.Single());
        Assert.AreEqual(1, responses.Compressions);
        Assert.IsEmpty(coding.Options);
        Assert.AreEqual(0, coding.Compressions);
    }

    [TestMethod]
    public async Task FailedSelectionShouldRemainEffectiveAndAllowRetryWithoutDuplicateNotifications()
    {
        var manager = CreateManagerWithModels("First", "Second");
        await using var host = await WorkTaskTestHost.OpenChatAsync(manager, new EmptySessionStore());
        var task = host.WorkTasks.Single();
        using var chat = new ChatViewModel(task);
        var failures = System.Threading.Channels.Channel.CreateUnbounded<Exception>();
        host.ConfigurationSaveFailed += (_, error) => failures.Writer.TryWrite(error);
        var original = task.Info;
        var notifications = new List<string?>();
        chat.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        string file = host.Paths.WorkTasksFile.FullName;
        File.Move(file, file + ".backup");
        Directory.CreateDirectory(file);
        chat.SelectedModel = chat.AvailableModels[1];
        chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.Last();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await failures.Reader.ReadAsync(timeout.Token);
        await failures.Reader.ReadAsync(timeout.Token);
        Assert.AreSame(original, task.Info);
        Assert.AreEqual("fake/Second", task.EffectiveInfo.ModelReference);
        Assert.AreEqual(ReasoningEffort.High, task.EffectiveInfo.ReasoningEffort);

        Directory.Delete(file);
        File.Move(file + ".backup", file);
        var saved = WaitForSelectionAsync(task, "fake/Second", ReasoningEffort.High);
        chat.SelectedModel = chat.AvailableModels[1];
        chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.Last();
        await saved;
        task.RequireRuntime().NotifyModelsChanged();
        Assert.AreEqual(task.EffectiveInfo, (await new WorkTaskStore(host.Paths).LoadAsync()).Single());
        Assert.AreEqual(1, notifications.Count(name => name == nameof(chat.SelectedModel)));
        Assert.AreEqual(1, notifications.Count(name => name == nameof(chat.SelectedReasoningEffort)));
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task SendShouldPassSharedSettingsInstance()
    {
        var manager = CreateManager();
        var runner = new SettingsRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var chat = new ChatViewModel(host.WorkTasks.Single()) { InputText = "task" };

        await ((SimpleAsyncCommand)chat.SendCommand).ExecuteAsync();

        Assert.AreSame(chat.RunOptions, runner.Options.Single());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task LoopShouldConsumeLatestSettingsOnNextIteration()
    {
        var manager = CreateManager();
        var runner = new SettingsRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var chat = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "task",
            LoopOptions = { IsEnabled = true, ConversationMode = LoopConversationMode.Append },
        };
        runner.AfterRun = count =>
        {
            chat.RunOptions.EnableAutomaticCompression = true;
            chat.RunOptions.EnableDotNetRun = true;
            chat.SelectedReasoningEffort = chat.AvailableReasoningEfforts.Last();
            chat.LoopOptions.MaximumIterations = 2;
        };

        await ((SimpleAsyncCommand)chat.SendCommand).ExecuteAsync();

        CollectionAssert.AreEqual(new[] { (false, false, (ReasoningEffort?)null), (true, true, (ReasoningEffort?)ReasoningEffort.High) }, runner.Values);
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task NewLoopShouldInitializeCurrentStateWithoutChangingNextRunPreference()
    {
        var manager = CreateManager();
        var runner = new SettingsRunner(manager);
        await using var host = await OpenChatAsync(manager, runner);
        using var chat = new ChatViewModel(host.WorkTasks.Single())
        {
            InputText = "task",
            LoopOptions = { IsEnabled = true },
        };
        chat.LoopOptions.MaximumIterations = 1;

        await ((SimpleAsyncCommand)chat.SendCommand).ExecuteAsync();

        Assert.IsTrue(runner.Options.Count == 1 && chat.LoopOptions.IsEnabled);
    }

    private sealed class SettingsRunner(CopilotChatManager manager) : ICodingChatRunner
    {
        public List<(string, ReasoningEffort?, string?)> Requests { get; } = [];
        public List<CodingChatRunOptions> Options { get; } = [];
        public List<(bool, bool, ReasoningEffort?)> Values { get; } = [];
        public Action<int>? AfterRun { get; set; }
        public int Compressions { get; private set; }

        public Task<bool> TryCompactConversationAsync(CopilotChatSession session, string? instructions, CancellationToken cancellationToken)
        {
            Compressions++;
            return Task.FromResult(true);
        }

        public async Task<ICodingAgentRunResult> RunAsync(IReadOnlyList<AIContent> contents,
            CodingToolContext toolContext, CancellationToken cancellationToken)
        {
            var options = toolContext.Options;
            var endpoints = manager.AgentApiEndpointManager;
            if (endpoints.GetSupportedModels().Count > 0)
                Requests.Add((endpoints.PrimaryModel.ModelDefinition.ModelName, options.ReasoningEffort, toolContext.WorkspacePath));
            Options.Add(options);
            Values.Add((options.EnableAutomaticCompression, options.EnableDotNetRun, options.ReasoningEffort));
            await manager.AppendMessageAsync(CopilotChatMessage.CreateUser(contents), cancellationToken);
            var message = CopilotChatMessage.CreateAssistant("done", isPresetInfo: false);
            await manager.SelectedSession.AddMessageAsync(message);
            AfterRun?.Invoke(Options.Count);
            return new CompletedCodingAgentRunResult(message, Task.FromResult<string?>("done"));
        }
    }

    private sealed class ImmediateRunner(CopilotChatManager manager) : ICodingChatRunner
    {
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int RunCount { get; private set; }

        public IReadOnlyList<AIContent>? ObservedContents { get; private set; }

        public async Task<ICodingAgentRunResult> RunAsync(
            IReadOnlyList<AIContent> contents,
            CodingToolContext toolContext,
            CancellationToken cancellationToken)
        {
            RunCount++;
            ObservedContents = contents;
            await manager.AppendMessageAsync(CopilotChatMessage.CreateUser(contents), cancellationToken);
            var assistantMessage = CopilotChatMessage.CreateAssistant("完成", isPresetInfo: false);
            await manager.SelectedSession.AddMessageAsync(assistantMessage);
            Completed.TrySetResult();
            return new CompletedCodingAgentRunResult(assistantMessage, Task.FromResult<string?>("完成"));
        }
    }

    private sealed class FailingRunner(Exception exception) : ICodingChatRunner
    {
        public Task<ICodingAgentRunResult> RunAsync(
            IReadOnlyList<AIContent> contents,
            CodingToolContext toolContext,
            CancellationToken cancellationToken) =>
            Task.FromException<ICodingAgentRunResult>(exception);
    }

    private sealed class CompletingRunner(CopilotChatManager manager) : ICodingChatRunner
    {
        private readonly TaskCompletionSource<string?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int RunCount { get; private set; }

        public CancellationToken CancellationToken { get; private set; }

        public IReadOnlyList<AIContent>? ObservedContents { get; private set; }

        public bool ObservedAutomaticCompressionEnabled { get; private set; }

        public async Task<ICodingAgentRunResult> RunAsync(
            IReadOnlyList<AIContent> contents,
            CodingToolContext toolContext,
            CancellationToken cancellationToken)
        {
            RunCount++;
            CancellationToken = cancellationToken;
            ObservedContents = contents;
            ObservedAutomaticCompressionEnabled = toolContext.Options.EnableAutomaticCompression;
            await manager.AppendMessageAsync(CopilotChatMessage.CreateUser(contents), cancellationToken);
            var assistantMessage = CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, isPresetInfo: false);
            await manager.SelectedSession.AddMessageAsync(assistantMessage);
            Started.TrySetResult();
            return new CompletedCodingAgentRunResult(assistantMessage, _completion.Task);
        }

        public void Complete() => _completion.TrySetResult("完成");
    }

    private sealed class CancelableRunner(CopilotChatManager manager) : ICodingChatRunner
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Injected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken CancellationToken { get; private set; }

        public IReadOnlyList<AIContent>? ObservedContents { get; private set; }

        public string? InjectedText { get; private set; }

        public async Task<ICodingAgentRunResult> RunAsync(
            IReadOnlyList<AIContent> contents,
            CodingToolContext toolContext,
            CancellationToken cancellationToken)
        {
            CancellationToken = cancellationToken;
            ObservedContents = contents;
            await manager.AppendMessageAsync(CopilotChatMessage.CreateUser(contents), cancellationToken);
            var assistantMessage = CopilotChatMessage.CreateAssistant(CopilotChatMessage.PlaceholderContent, isPresetInfo: false);
            await manager.SelectedSession.AddMessageAsync(assistantMessage);
            Started.TrySetResult();
            return new CompletedCodingAgentRunResult(assistantMessage, WaitForCancellationAsync(cancellationToken));
        }

        public Task InjectMessageAsync(
            IReadOnlyList<AIContent> contents,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            InjectedText = Assert.IsInstanceOfType<TextContent>(contents[0]).Text;
            Injected.TrySetResult();
            return Task.CompletedTask;
        }

        private async Task<string?> WaitForCancellationAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return null;
            }
            finally
            {
                Canceled.TrySetResult();
            }
        }
    }

    private sealed class EmptySessionStore : ICodingChatSessionStore
    {
        public int SnapshotRequestCount { get; private set; }
        public CopilotChatSession? SnapshotSession { get; init; }
        public IOException? SaveFailure { get; init; }
        public (CopilotChatSession, SessionSnapshotId)? SnapshotRequest { get; private set; }
        public Task<IReadOnlyList<CopilotChatSessionSummary>> ListSessionsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<CopilotChatSessionSummary>>([]);

        public Task<CopilotChatSession> LoadSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
            => throw new FileNotFoundException();

        public Task<CopilotChatSession> CreateSessionFromSnapshotAsync(CopilotChatSession sourceSession, CopilotChatMessage message, CancellationToken cancellationToken = default)
        {
            SnapshotRequestCount++;
            SnapshotRequest = (sourceSession, message.SessionSnapshotId);
            return SnapshotSession is { } session ? Task.FromResult(session) : throw new IOException("Snapshot unavailable.");
        }

        public Task<bool> DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task SaveSnapshotAsync(CopilotChatSession session, SessionSnapshotId snapshotId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SaveSessionAsync(CopilotChatSession session, CancellationToken cancellationToken = default)
            => SaveFailure is { } exception ? Task.FromException(exception) : Task.CompletedTask;
    }
}
