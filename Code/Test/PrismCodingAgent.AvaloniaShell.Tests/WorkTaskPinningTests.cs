using System.Collections.Specialized;
using System.Text.Json;
using AgentLib;
using PrismCodingAgent.CodingShell.Abilities;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class WorkTaskPinningTests
{
    [TestMethod]
    public async Task PinningShouldMoveTaskToTopWithoutChangingSelection()
    {
        var first = CreateTask("First");
        var second = CreateTask("Second");
        await using var shell = MainViewModel.CreateForTests(first, second);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        Assert.AreEqual((second, first), (shell.FilteredWorkTasks[0], shell.ActiveWorkTask));
    }

    [TestMethod]
    public async Task PinningAgainShouldKeepTaskAtTop()
    {
        var first = CreateTask("First");
        var second = CreateTask("Second");
        await using var shell = MainViewModel.CreateForTests(first, second);
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        CollectionAssert.AreEqual(new[] { second, first }, shell.FilteredWorkTasks.ToArray());
    }

    [TestMethod]
    public async Task LastMovedTaskShouldPrecedePreviouslyMovedTasks()
    {
        var first = CreateTask("First");
        var second = CreateTask("Second");
        var third = CreateTask("Third");
        await using var shell = MainViewModel.CreateForTests(first, second, third);
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(third);

        CollectionAssert.AreEqual(new[] { third, second, first }, shell.FilteredWorkTasks.ToArray());
    }

    [TestMethod]
    public async Task SearchChangesShouldPreserveTaskOrder()
    {
        var first = CreateTask("First");
        var second = CreateTask("Second");
        await using var shell = MainViewModel.CreateForTests(first, second);
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);
        shell.WorkTaskSearchText = "No match";

        shell.WorkTaskSearchText = string.Empty;

        CollectionAssert.AreEqual(new[] { second, first }, shell.FilteredWorkTasks.ToArray());
    }

    [TestMethod]
    public async Task PinningShouldChangePersistenceOrder()
    {
        var first = CreateTask("First");
        var second = CreateTask("Second");
        await using var shell = MainViewModel.CreateForTests(first, second);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        CollectionAssert.AreEqual(new[] { second, first }, shell.WorkTasks.ToArray());
    }

    [TestMethod]
    public void LegacyPinStateShouldBeIgnoredAndNotSerialized()
    {
        var record = JsonSerializer.Deserialize<WorkTaskRecord>("""{"DisplayName":"Legacy","IsPinned":true}""");

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(record));

        Assert.IsFalse(document.RootElement.TryGetProperty("IsPinned", out _));
    }

    [TestMethod]
    public async Task CreatingTaskShouldPlaceItAbovePreviouslyMovedTask()
    {
        await using var shell = await CreateShellAsync();
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(shell.ActiveWorkTask);

        await ((SimpleAsyncCommand)shell.CreateWorkTaskCommand).ExecuteAsync();

        Assert.AreEqual((2, shell.ActiveWorkTask, shell.ActiveWorkTask),
            (shell.WorkTasks.Count, shell.WorkTasks[0], shell.FilteredWorkTasks[0]));
    }

    [TestMethod]
    public async Task CreatePersistenceFailureShouldLeaveTasksAndSelectionUnchanged()
    {
        var paths = CreatePaths();
        await using var shell = await CreateShellAsync(paths);
        var original = shell.ActiveWorkTask;
        Directory.CreateDirectory(paths.WorkTasksFile.FullName);
        int collectionChanges = 0;
        ((INotifyCollectionChanged)shell.WorkTasks).CollectionChanged += (_, _) => collectionChanges++;

        await ((SimpleAsyncCommand)shell.CreateWorkTaskCommand).ExecuteAsync();

        Assert.AreEqual(0, collectionChanges);
        Assert.AreSame(original, shell.WorkTasks.Single());
        Assert.AreSame(original, shell.ActiveWorkTask);
        Assert.IsFalse(string.IsNullOrWhiteSpace(shell.ErrorMessage));
    }

    [TestMethod]
    public async Task SavingAfterPinningShouldPreserveTaskOrder()
    {
        var paths = CreatePaths();
        await using var shell = await CreateShellAsync(paths);
        var first = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand)shell.CreateWorkTaskCommand).ExecuteAsync();
        var second = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(first);
        shell.RenameWorkTaskCommand.Execute(first);
        first.EditedDisplayName = "Renamed";

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.SaveWorkTaskNameCommand).ExecuteAsync(first);
        var saved = await new WorkTaskStore(paths).LoadAsync();

        CollectionAssert.AreEqual(new[] { first.Id, second.Id }, saved.Select(task => task.Id).ToArray());
    }

    [TestMethod]
    public async Task RestoringTaskShouldPlaceItAbovePreviouslyMovedTask()
    {
        await using var shell = await CreateShellAsync();
        var original = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand)shell.CreateWorkTaskCommand).ExecuteAsync();
        var other = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.ArchiveWorkTaskCommand).ExecuteAsync(original);
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(other);
        var archived = shell.ArchivedWorkTasks.Single();

        await ((SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>)shell.RestoreWorkTaskCommand).ExecuteAsync(archived);

        CollectionAssert.AreEqual(new[] { original.Id, other.Id }, shell.FilteredWorkTasks.Select(task => task.Id).ToArray());
    }

    [TestMethod]
    public async Task RestoringTaskShouldPersistItAtTop()
    {
        var paths = CreatePaths();
        await using var shell = await CreateShellAsync(paths);
        var original = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand)shell.CreateWorkTaskCommand).ExecuteAsync();
        var other = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.ArchiveWorkTaskCommand).ExecuteAsync(original);
        var archived = shell.ArchivedWorkTasks.Single();

        await ((SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>)shell.RestoreWorkTaskCommand).ExecuteAsync(archived);
        var saved = await new WorkTaskStore(paths).LoadAsync();

        CollectionAssert.AreEqual(new[] { original.Id, other.Id }, saved.Select(task => task.Id).ToArray());
    }

    [TestMethod]
    public async Task PinningShouldImmediatelyPersistTaskOrder()
    {
        var paths = CreatePaths();
        await using var shell = await CreateShellAsync(paths);
        var first = shell.ActiveWorkTask;
        await ((SimpleAsyncCommand)shell.CreateWorkTaskCommand).ExecuteAsync();
        var second = shell.ActiveWorkTask;

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(first);
        var saved = await new WorkTaskStore(paths).LoadAsync();

        CollectionAssert.AreEqual(new[] { first.Id, second.Id }, saved.Select(task => task.Id).ToArray());
    }

    [TestMethod]
    public async Task ClosingShouldWaitForTaskRestorationToFinish()
    {
        var paths = CreatePaths();
        var dispatcher = new Dispatcher();
        var store = new WorkTaskStore(paths);
        var active = new WorkTaskRecord(Guid.NewGuid(), "Active", null, null, null);
        var archived = new WorkTaskRecord(Guid.NewGuid(), "Archived", null, null, null, IsArchived: true);
        await store.SaveAsync([active, archived]);
        var manager = new WorkTaskManager([active, archived], store);
        var runtime = await CodingWorkTaskRuntimeFactory.InitializeAsync(paths, dispatcher);
        var restoredRuntime = await CodingWorkTaskRuntimeFactory.InitializeAsync(paths, dispatcher);
        var ready = new TaskCompletionSource<CodingWorkTaskRuntime>(TaskCreationOptions.RunContinuationsAsynchronously);
        var abilities = new AbilityCatalog(paths.AbilitiesDirectory);
        var task = MainViewModel.CreateRuntimeTask(runtime, active, abilities);
        await using var shell = MainViewModel.Create([task], manager, runtime.SettingsService, () => ready.Task, abilities, paths);

        Task restore = ((SimpleAsyncCommand<ArchivedWorkTaskItemViewModel>)shell.RestoreWorkTaskCommand)
            .ExecuteAsync(shell.ArchivedWorkTasks.Single());
        Task close = shell.DisposeAsync().AsTask();
        bool closedBeforeRuntimeReady = close.IsCompleted;
        ready.SetResult(restoredRuntime);
        await Task.WhenAll(restore, close);

        var records = await store.LoadAsync();
        var expected = archived with { IsArchived = false, LastSessionId = restoredRuntime.Controller.SelectedSessionId };
        Assert.AreEqual((false, expected), (closedBeforeRuntimeReady, records[0]));
    }

    [TestMethod]
    public async Task CreatingTaskByNameShouldNotChangeSelection()
    {
        await using var shell = await CreateShellAsync();
        var original = shell.ActiveWorkTask;

        var created = await shell.CreateWorkTaskAsync("  New task  ");

        Assert.AreEqual((original, created, "New task"),
            (shell.ActiveWorkTask, shell.FindActiveWorkTask(created.Id), shell.WorkTaskRecords[0].DisplayName));
    }

    [TestMethod]
    public async Task RestoringTaskByIdShouldNotChangeSelection()
    {
        await using var shell = await CreateShellAsync();
        var original = shell.ActiveWorkTask;
        var task = await shell.CreateWorkTaskAsync();
        await shell.ArchiveWorkTaskAsync(task.Id);

        var restored = await shell.RestoreWorkTaskAsync(task.Id);

        Assert.AreEqual((original, task.Id, restored, true),
            (shell.ActiveWorkTask, restored.Id, shell.FindActiveWorkTask(task.Id), shell.IsArchiveEmpty));
    }

    [TestMethod]
    public async Task ArchivingLastTaskByIdShouldPropagateFailureWithoutChangingViews()
    {
        await using var shell = new MainViewModel();
        var original = shell.ActiveWorkTask;
        var records = shell.WorkTaskRecords;

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => shell.ArchiveWorkTaskAsync(original.Id));

        Assert.AreEqual((original, original, records, true, (string?)null),
            (shell.ActiveWorkTask, shell.WorkTasks.Single(), shell.WorkTaskRecords, shell.IsArchiveEmpty, shell.ErrorMessage));
    }

    private static WorkTaskItemViewModel CreateTask(string name)
        => new(new WorkTaskRecord(Guid.NewGuid(), name, null, null, null), new ChatViewModel(), new SessionListViewModel());

    private static CodingChatRoomPaths CreatePaths()
    {
        var paths = CodingChatRoomPaths.Create(Path.Join(Path.GetTempPath(), "CodingChatRoom-Pinning", Guid.NewGuid().ToString("N")));
        Console.WriteLine(paths.RootDirectory);
        return paths;
    }

    private static async Task<MainViewModel> CreateShellAsync(CodingChatRoomPaths? paths = null)
    {
        paths ??= CreatePaths();
        var runtime = await CodingWorkTaskRuntimeFactory.InitializeAsync(paths, new Dispatcher());
        var abilities = new AbilityCatalog(paths.AbilitiesDirectory);
        var record = new WorkTaskRecord(Guid.NewGuid(), "First", null, null, null);
        var task = MainViewModel.CreateRuntimeTask(runtime, record, abilities);
        var manager = new WorkTaskManager([record], new WorkTaskStore(paths));
        return MainViewModel.Create([task], manager, runtime.SettingsService,
            () => CodingWorkTaskRuntimeFactory.InitializeAsync(paths, new Dispatcher()), abilities, paths);
    }

    private sealed class Dispatcher : IMainThreadDispatcher
    {
        public Task InvokeAsync(Func<Task> action) => action();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action) => action();
        public bool CheckAccess() => true;
    }
}
