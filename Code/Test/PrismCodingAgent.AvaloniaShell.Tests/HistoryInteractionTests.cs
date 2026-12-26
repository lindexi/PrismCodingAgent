using AgentLib.Logging.Sessions;
using AgentLib;
using AgentLib.Logging;
using AgentLib.Model;
using PrismCodingAgent.CodingShell.Services.Sessions;
using PrismCodingAgent.CodingShell.ViewModels;
using CodingChatApplicationTestFactory = global::PrismCodingAgent.AvaloniaShell.Tests.CodingWorkTaskControllerTestFactory;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class HistoryInteractionTests
{
    private static CopilotChatManager CreateManager()
    {
        var store = new FileCopilotChatSessionStore(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        return new CopilotChatManager();
    }

    [TestMethod]
    public void SessionSubtitleShouldIncludeOnlyFullTimestamp()
    {
        var item = new SessionItemViewModel(new CopilotChatSessionSummary
        {
            SessionId = Guid.NewGuid(),
            Title = "History",
            StartedTime = new DateTimeOffset(2026, 9, 30, 15, 10, 42, TimeSpan.Zero),
            MessageCount = 4,
        });

        string expected = Lang.Current.Session.Subtitle.ToString("2026-09-30 15:10:42");
        Assert.AreEqual(expected, item.Subtitle);
    }

    [TestMethod]
    public void InitialSessionShouldBeMarkedCurrent()
    {
        var vm = CreateViewModel(new StreamingStore());
        Assert.IsTrue(vm.Sessions.Single().IsCurrent);
    }

    [TestMethod]
    public async Task SwitchingSessionShouldMoveCurrentMarker()
    {
        var store = new StreamingStore();
        store.Continue.TrySetResult();
        var vm = CreateViewModel(store);
        await vm.LoadAsync();
        var item = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        var shell = MainViewModel.CreateForTests(vm, new ChatViewModel());
        shell.OpenSessionCommand.Execute(item);
        await WaitUntilAsync(() => vm.SelectedSession?.SessionId == item.SessionId);
        Assert.AreEqual(item.SessionId, vm.Sessions.Single(candidate => candidate.IsCurrent).SessionId);
    }

    [TestMethod]
    public async Task SwitchingSessionShouldOnlyChangeActiveWorkTask()
    {
        Guid targetSessionId = Guid.NewGuid();
        var firstStore = new StreamingStore(targetSessionId);
        var secondStore = new StreamingStore(targetSessionId);
        firstStore.Continue.TrySetResult();
        secondStore.Continue.TrySetResult();
        var firstManager = CreateManager();
        var secondManager = CreateManager();
        var firstSessions = new SessionListViewModel(
            CodingChatApplicationTestFactory.CreateApplication(firstManager, firstStore));
        var secondSessions = new SessionListViewModel(
            CodingChatApplicationTestFactory.CreateApplication(secondManager, secondStore));
        await firstSessions.LoadAsync();
        await secondSessions.LoadAsync();
        var firstTask = new WorkTaskItemViewModel(new() { Id = Guid.NewGuid(), DisplayName = "First" }, new ChatViewModel(), firstSessions);
        var secondTask = new WorkTaskItemViewModel(new() { Id = Guid.NewGuid(), DisplayName = "Second" }, new ChatViewModel(), secondSessions);
        var shell = MainViewModel.CreateForTests(firstTask, secondTask);
        shell.ActivateWorkTaskCommand.Execute(secondTask);
        Guid firstSessionId = firstManager.SelectedSession.SessionId;
        SessionItemViewModel targetSession = secondSessions.Sessions.Single(
            item => item.SessionId == targetSessionId);

        shell.OpenSessionCommand.Execute(targetSession);
        await WaitUntilAsync(() => secondManager.SelectedSession.SessionId == targetSessionId);

        Assert.AreEqual((firstSessionId, targetSessionId),
            (firstManager.SelectedSession.SessionId, secondManager.SelectedSession.SessionId));
    }

    [TestMethod]
    public async Task DeletingCurrentSessionShouldMarkReplacement()
    {
        var store = new StreamingStore();
        store.Continue.TrySetResult();
        var vm = CreateViewModel(store);
        await vm.LoadAsync();
        var item = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        var shell = MainViewModel.CreateForTests(vm, new ChatViewModel());
        shell.OpenSessionCommand.Execute(item);
        await WaitUntilAsync(() => vm.SelectedSession?.SessionId == item.SessionId);
        vm.DeleteSessionCommand.Execute(item);
        Assert.AreEqual(vm.SelectedSession?.SessionId, vm.Sessions.Single(candidate => candidate.IsCurrent).SessionId);
    }

    [TestMethod]
    public void CancellingTitleEditShouldRestoreDisplayWithoutChangingTitle()
    {
        var vm = CreateViewModel(new StreamingStore());
        var item = vm.Sessions.Single();
        string title = item.Title;
        vm.EditTitleCommand.Execute(item);
        item.EditedTitle = "Uncommitted title";
        vm.CancelEditCommand.Execute(item);
        Assert.AreEqual((false, title), (item.IsEditing, item.Title));
    }

    [TestMethod]
    public async Task FirstItemShouldAppearBeforeLoadingCompletes()
    {
        var store = new StreamingStore();
        var vm = CreateViewModel(store);
        Task loading = vm.LoadAsync();
        Assert.IsTrue(vm.IsLoading && vm.Sessions.Any(item => item.SessionId == store.Session.SessionId));
        store.Continue.TrySetResult();
        await loading;
    }

    [TestMethod]
    public async Task CommandsShouldRemainEnabledDuringLoading()
    {
        var store = new StreamingStore();
        var vm = CreateViewModel(store);
        var shell = MainViewModel.CreateForTests(vm, new ChatViewModel());
        Task loading = vm.LoadAsync();
        var item = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        bool enabled = shell.OpenSessionCommand.CanExecute(item)
            && vm.EditTitleCommand.CanExecute(item) && vm.DeleteSessionCommand.CanExecute(item);
        store.Continue.TrySetResult();
        await loading;
        Assert.IsTrue(enabled);
    }

    [TestMethod]
    public async Task LaterItemsShouldPreserveTitleEditAndItemIdentity()
    {
        var store = new StreamingStore();
        var vm = CreateViewModel(store);
        Task loading = vm.LoadAsync();
        var item = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        vm.EditTitleCommand.Execute(item);
        item.EditedTitle = "Unfinished edit";
        store.Continue.TrySetResult();
        await loading;
        Assert.IsTrue(ReferenceEquals(item, vm.Sessions.Single(candidate => candidate.SessionId == item.SessionId))
            && item.IsEditing && item.EditedTitle == "Unfinished edit");
    }

    [TestMethod]
    public async Task DeletedSessionShouldNotReturnFromPendingLoad()
    {
        var store = new StreamingStore();
        var vm = CreateViewModel(store);
        Task loading = vm.LoadAsync();
        var item = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        vm.DeleteSessionCommand.Execute(item);
        store.Continue.TrySetResult();
        await loading;
        Assert.IsFalse(vm.Sessions.Any(candidate => candidate.SessionId == item.SessionId));
    }

    [TestMethod]
    public async Task RenamedTitleShouldNotBeOverwrittenByPendingLoad()
    {
        var store = new StreamingStore();
        var vm = CreateViewModel(store);
        Task loading = vm.LoadAsync();
        var item = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        item.EditedTitle = "A complete title longer than twenty characters";
        vm.SaveTitleCommand.Execute(item);
        store.Continue.TrySetResult();
        await loading;
        Assert.AreEqual("A complete title longer than twenty characters",
            vm.Sessions.Single(candidate => candidate.SessionId == item.SessionId).Title);
    }

    [TestMethod]
    public async Task ReturningToHistoryShouldNotReload()
    {
        var store = new StreamingStore();
        store.Continue.TrySetResult();
        var vm = CreateViewModel(store);
        await vm.LoadAsync();
        await vm.LoadAsync();
        Assert.AreEqual(1, store.LoadCount);
    }

    [TestMethod]
    public async Task DuplicateSummariesShouldAppearOnlyOnce()
    {
        var store = new StreamingStore();
        store.Continue.TrySetResult();
        var vm = CreateViewModel(store);
        await vm.LoadAsync();
        Assert.AreEqual(1, vm.Sessions.Count(item => item.SessionId == store.Session.SessionId));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HistoryNavigationShouldRemainEnabledWhileLoading(bool taskHistory)
    {
        var store = new StreamingStore();
        var shell = MainViewModel.CreateForTests(CreateViewModel(store), new ChatViewModel());
        var command = taskHistory ? shell.OpenTaskHistoryCommand : shell.OpenHistoryCommand;
        try
        {
            command.Execute(null);
            shell.CloseHistoryCommand.Execute(null);
            Assert.IsTrue(command.CanExecute(null));
        }
        finally { store.Continue.TrySetResult(); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HistoryNavigationShouldReopenBeforeLoadingCompletes(bool taskHistory)
    {
        var store = new StreamingStore();
        var shell = MainViewModel.CreateForTests(CreateViewModel(store), new ChatViewModel());
        var command = taskHistory ? shell.OpenTaskHistoryCommand : shell.OpenHistoryCommand;
        try
        {
            command.Execute(null);
            shell.CloseHistoryCommand.Execute(null);
            command.Execute(null);
            Assert.IsTrue(shell.IsHistoryOpen);
        }
        finally { store.Continue.TrySetResult(); }
    }

    [TestMethod]
    public void ReenteringHistoryDuringLoadingShouldNotStartDuplicateRead()
    {
        var store = new StreamingStore();
        var shell = MainViewModel.CreateForTests(CreateViewModel(store), new ChatViewModel());
        try
        {
            shell.OpenHistoryCommand.Execute(null);
            shell.CloseHistoryCommand.Execute(null);
            shell.OpenHistoryCommand.Execute(null);
            shell.OpenTaskHistoryCommand.Execute(null);
            Assert.AreEqual(1, store.LoadCount);
        }
        finally { store.Continue.TrySetResult(); }
    }

    [TestMethod]
    public async Task SearchShouldApplyToItemsArrivingDuringLoad()
    {
        var store = new StreamingStore();
        using var vm = CreateViewModel(store);
        Task loading = vm.LoadAsync();
        vm.SearchText = "Later result";
        store.LaterTitle = "Later result";
        store.Continue.TrySetResult();
        await loading;
        Assert.AreEqual("Later result", vm.Sessions.Single().Title);
    }

    [TestMethod]
    public async Task CancellationShouldKeepReadItemsAndAllowRetry()
    {
        var store = new StreamingStore();
        using var vm = CreateViewModel(store);
        using var cancellation = new CancellationTokenSource();
        Task loading = vm.LoadAsync(cancellation.Token);
        cancellation.Cancel();
        await loading;
        store.Continue.TrySetResult();
        await vm.LoadAsync();
        Assert.AreEqual((false, 2, 1), (vm.IsLoading, store.LoadCount,
            vm.Sessions.Count(item => item.SessionId == store.Session.SessionId)));
    }

    [TestMethod]
    public async Task ReadFailureShouldKeepReadItemsAndAllowRetry()
    {
        var store = new StreamingStore { FailRead = true };
        store.Continue.TrySetResult();
        using var vm = CreateViewModel(store);
        await vm.LoadAsync();
        Assert.AreEqual(Lang.Current.History.LoadFailed.ToString(), vm.ErrorMessage);
        store.FailRead = false;
        await vm.LoadAsync();
        Assert.AreEqual((false, 2, 1), (vm.IsLoading, store.LoadCount,
            vm.Sessions.Count(item => item.SessionId == store.Session.SessionId)));
    }

    [TestMethod]
    public async Task ReloadShouldUpdateMetadataAndRemoveMissingHistory()
    {
        var store = new StreamingStore();
        store.Continue.TrySetResult();
        using var vm = CreateViewModel(store);
        await vm.LoadAsync();
        var originalItem = vm.Sessions.Single(item => item.SessionId == store.Session.SessionId);
        store.Session.SetTitle("Updated on disk");
        store.IncludeLater = false;
        vm.ReloadCommand.Execute(null);
        await WaitUntilAsync(() => !vm.IsLoading);
        Assert.AreEqual((2, "Updated on disk", originalItem),
            (vm.Sessions.Count, originalItem.Title, vm.Sessions.Single(item => item.SessionId == store.Session.SessionId)));
    }

    [TestMethod]
    public async Task AppendingHistoryShouldNotResetVisibleItems()
    {
        var store = new StreamingStore();
        using var vm = CreateViewModel(store);
        int resets = 0;
        vm.Sessions.CollectionChanged += (_, args) => resets += args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset ? 1 : 0;
        Task loading = vm.LoadAsync();
        store.Continue.TrySetResult();
        await loading;
        Assert.AreEqual(0, resets);
    }

    [TestMethod]
    public async Task FailedOpenShouldReturnFalseAndKeepCurrentSession()
    {
        var store = new StreamingStore { FailOpen = true };
        store.Continue.TrySetResult();
        using var vm = CreateViewModel(store);
        await vm.LoadAsync();
        Guid? selectedId = vm.SelectedSession?.SessionId;
        bool opened = await vm.OpenSessionAsync(vm.Sessions.Single(item => item.SessionId == store.Session.SessionId));
        Assert.AreEqual((false, selectedId, Lang.Current.History.OperationFailed.ToString()),
            (opened, vm.SelectedSession?.SessionId, vm.ErrorMessage));
    }

    [TestMethod]
    public async Task LargeHistoryShouldAppendWithoutResettingOrLosingItems()
    {
        var store = new StreamingStore { AdditionalCount = 2000 };
        store.Continue.TrySetResult();
        using var vm = CreateViewModel(store);
        int resets = 0;
        vm.Sessions.CollectionChanged += (_, args) => resets += args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset ? 1 : 0;
        await vm.LoadAsync();
        Assert.AreEqual((2003, 0), (vm.Sessions.Count, resets));
    }

    private static SessionListViewModel CreateViewModel(StreamingStore store) => new(
        CodingChatApplicationTestFactory.CreateApplication(CreateManager(), store));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        while (!condition())
        {
            await Task.Delay(10, cancellationTokenSource.Token);
        }
    }

    private sealed class StreamingStore : ICodingChatSessionStore
    {
        public StreamingStore()
            : this(Guid.NewGuid())
        {
        }

        public StreamingStore(Guid sessionId)
        {
            var store = new FileCopilotChatSessionStore(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            DateTimeOffset startedTime = DateTimeOffset.Now;
            Session = new CopilotChatSession(store.CreateStorage(sessionId, startedTime), sessionId, startedTime,
                new CopilotChatManager().ChatLogger);
        }

        public CopilotChatSession Session { get; }
        public TaskCompletionSource Continue { get; } = new();
        public int LoadCount { get; private set; }
        public string LaterTitle { get; set; } = "Later";
        public bool IncludeLater { get; set; } = true;
        public bool FailRead { get; set; }
        public bool FailOpen { get; set; }
        public int AdditionalCount { get; set; }

        public async IAsyncEnumerable<CopilotChatSessionSummary> EnumerateSessionsAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            LoadCount++;
            var summary = new CopilotChatSessionSummary
            {
                SessionId = Session.SessionId, Title = Session.Title,
                StartedTime = Session.StartedTime, MessageCount = 0,
            };
            yield return summary;
            await Continue.Task.WaitAsync(cancellationToken);
            if (FailRead) throw new System.IO.IOException("Read failed");
            yield return summary;
            if (IncludeLater) yield return summary with { SessionId = Guid.NewGuid(), Title = LaterTitle };
            for (int index = 0; index < AdditionalCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return summary with { SessionId = Guid.NewGuid() };
            }
        }

        public Task<IReadOnlyList<CopilotChatSessionSummary>> ListSessionsAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<CopilotChatSession> LoadSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
            => FailOpen ? Task.FromException<CopilotChatSession>(new System.IO.IOException("Open failed")) : Task.FromResult(Session);
        public Task<CopilotChatSession> CreateSessionFromSnapshotAsync(CopilotChatSession sourceSession, CopilotChatMessage message, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<bool> DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
        public Task SaveSnapshotAsync(CopilotChatSession session, SessionSnapshotId snapshotId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SaveSessionAsync(CopilotChatSession session, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
