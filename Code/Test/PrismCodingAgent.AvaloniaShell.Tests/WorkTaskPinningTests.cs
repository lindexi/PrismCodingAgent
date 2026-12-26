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
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First", "Second");
        var first = shell.WorkTasks[0];
        var second = shell.WorkTasks[1];

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        Assert.AreEqual((second, first), (shell.FilteredWorkTasks[0], shell.ActiveWorkTask));
    }

    [TestMethod]
    public async Task PinningAgainShouldKeepTaskAtTop()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First", "Second");
        var first = shell.WorkTasks[0];
        var second = shell.WorkTasks[1];
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        CollectionAssert.AreEqual(new[] { second, first }, shell.FilteredWorkTasks.ToArray());
    }

    [TestMethod]
    public async Task LastMovedTaskShouldPrecedePreviouslyMovedTasks()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First", "Second", "Third");
        var first = shell.WorkTasks[0];
        var second = shell.WorkTasks[1];
        var third = shell.WorkTasks[2];
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(third);

        CollectionAssert.AreEqual(new[] { third, second, first }, shell.FilteredWorkTasks.ToArray());
    }

    [TestMethod]
    public async Task SearchChangesShouldPreserveTaskOrder()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First", "Second");
        var first = shell.WorkTasks[0];
        var second = shell.WorkTasks[1];
        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);
        shell.WorkTaskSearchText = "No match";

        shell.WorkTaskSearchText = string.Empty;

        CollectionAssert.AreEqual(new[] { second, first }, shell.FilteredWorkTasks.ToArray());
    }

    [TestMethod]
    public async Task PinningShouldChangePersistenceOrder()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First", "Second");
        var first = shell.WorkTasks[0];
        var second = shell.WorkTasks[1];

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.PinWorkTaskCommand).ExecuteAsync(second);

        CollectionAssert.AreEqual(new[] { second, first }, shell.WorkTasks.ToArray());
    }

    [TestMethod]
    public void LegacyPinStateShouldBeIgnoredAndNotSerialized()
    {
        var record = JsonSerializer.Deserialize<WorkTaskInfo>("""{"DisplayName":"Legacy","IsPinned":true}""");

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
        File.Delete(paths.WorkTasksFile.FullName);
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

        await ((SimpleAsyncCommand<WorkTaskInfo>)shell.RestoreWorkTaskCommand).ExecuteAsync(archived);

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

        await ((SimpleAsyncCommand<WorkTaskInfo>)shell.RestoreWorkTaskCommand).ExecuteAsync(archived);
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
    [DataRow(true)]
    [DataRow(false)]
    public async Task ClosingShouldWaitForTaskRestorationToFinish(bool useView)
    {
        var paths = CreatePaths();
        var dispatcher = new Dispatcher();
        var store = new WorkTaskStore(paths);
        var active = new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = "Active" };
        var archived = new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = "Archived", IsArchived = true };
        await store.SaveAsync([active, archived]);
        await using var application = await CodingAgentApplication.OpenAsync(paths, dispatcher);
        await using var shell = useView ? MainViewModel.Create(application, new AbilityCatalog(paths.AbilitiesDirectory)) : null;
        Guid? restoredSessionId = null;
        application.CollectionChanged += (_, _) => restoredSessionId = application.Find(archived.Id)?.State?.SessionId;
        dispatcher.Pause = true;
        Task restore = shell is null ? application.WorkTasks[1].RestoreAsync()
            : ((SimpleAsyncCommand<WorkTaskInfo>)shell.RestoreWorkTaskCommand).ExecuteAsync(archived);
        await dispatcher.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task close = (shell is null ? application.DisposeAsync() : shell.DisposeAsync()).AsTask();
        bool closedBeforeRuntimeReady = close.IsCompleted;
        dispatcher.Ready.SetResult();
        await Task.WhenAll(restore, close);

        var records = await store.LoadAsync();
        Assert.IsNotNull(restoredSessionId);
        var expected = archived with { IsArchived = false, LastSessionId = restoredSessionId };
        Assert.AreEqual((false, expected), (closedBeforeRuntimeReady, records[0]));
    }

    [TestMethod]
    public async Task CreatingTaskByNameShouldNotChangeSelection()
    {
        await using var shell = await CreateShellAsync();
        var original = shell.ActiveWorkTask;

        var created = await shell.Application.CreateWorkTaskAsync("  New task  ");

        Assert.AreEqual((original, created, "New task"),
            (shell.ActiveWorkTask, shell.FindActiveWorkTask(created.Id)?.WorkTask, shell.Application.WorkTasks[0].Info.DisplayName));
    }

    [TestMethod]
    public async Task RestoringTaskByIdShouldNotChangeSelection()
    {
        await using var shell = await CreateShellAsync();
        var original = shell.ActiveWorkTask;
        var task = await shell.Application.CreateWorkTaskAsync();
        await task.ArchiveAsync();

        await task.RestoreAsync();
        var restored = shell.Application.WorkTasks[0];
        Assert.AreSame(task, restored);

        Assert.AreEqual((original, task.Id, restored, true),
            (shell.ActiveWorkTask, restored.Id, shell.FindActiveWorkTask(task.Id)?.WorkTask, shell.IsArchiveEmpty));
    }

    [TestMethod]
    public async Task ArchivingLastTaskByIdShouldPropagateFailureWithoutChangingViews()
    {
        await using var shell = await CreateShellAsync();
        var original = shell.ActiveWorkTask;
        var records = shell.Application.WorkTasks;

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(original.WorkTask.ArchiveAsync);

        Assert.AreEqual((original, original, records, true, (string?)null),
            (shell.ActiveWorkTask, shell.WorkTasks.Single(), shell.Application.WorkTasks, shell.IsArchiveEmpty, shell.ErrorMessage));
    }

    private static CodingChatRoomPaths CreatePaths()
    {
        var paths = CodingChatRoomPaths.Create(Path.Join(Path.GetTempPath(), "CodingChatRoom-Pinning", Guid.NewGuid().ToString("N")));
        Console.WriteLine(paths.RootDirectory);
        return paths;
    }

    private static async Task<MainViewModel> CreateShellAsync(CodingChatRoomPaths? paths = null)
    {
        paths ??= CreatePaths();
        var application = await CodingAgentApplication.OpenAsync(paths, new Dispatcher());
        return MainViewModel.Create(application, new AbilityCatalog(paths.AbilitiesDirectory));
    }

    private sealed class Dispatcher : IMainThreadDispatcher
    {
        internal bool Pause { get; set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task InvokeAsync(Func<Task> action)
        {
            if (Pause)
            {
                Entered.TrySetResult();
                await Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            await action();
        }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action) => action();
        public bool CheckAccess() => true;
    }
}
