using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class WorkTaskManagerTests
{
    [TestMethod]
    public void InitialRecordsShouldBeAReadOnlySnapshotWithActiveTasksFirst()
    {
        WorkTaskRecord archivedFirst = Record("Archived first", isArchived: true);
        WorkTaskRecord archivedSecond = Record("Archived second", isArchived: true);
        WorkTaskRecord first = Record("First");
        WorkTaskRecord second = Record("Second");
        WorkTaskRecord[] input = [archivedFirst, first, archivedSecond, second];

        var manager = new WorkTaskManager(input);
        input[1] = Record("Replaced input");

        CollectionAssert.AreEqual(new[] { first, second, archivedFirst, archivedSecond }, manager.Records.ToArray());
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<WorkTaskRecord>)manager.Records).RemoveAt(0));
    }

    [TestMethod]
    public async Task CreateAndRenameShouldPersistTheNewTaskAtTheTopWithTheSameId()
    {
        (_, WorkTaskStore store) = CreateStore();
        WorkTaskRecord existing = Record("Existing");
        var manager = new WorkTaskManager([existing], store);

        WorkTaskRecord created = await manager.CreateAsync("New task", "workspace", "provider/model", ReasoningEffort.High);
        WorkTaskRecord renamed = await manager.RenameAsync(created.Id, "  Renamed  ");

        Assert.AreNotEqual(Guid.Empty, created.Id);
        Assert.AreEqual(created with { DisplayName = "Renamed" }, renamed);
        CollectionAssert.AreEqual(new[] { renamed, existing }, (await store.LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task MovingAnActiveTaskToTheTopShouldPersistTheNewOrder()
    {
        (_, WorkTaskStore store) = CreateStore();
        WorkTaskRecord first = Record("First");
        WorkTaskRecord second = Record("Second");
        WorkTaskRecord archived = Record("Archived", isArchived: true);
        var manager = new WorkTaskManager([first, second, archived], store);

        await manager.MoveToTopAsync(second.Id);

        CollectionAssert.AreEqual(new[] { second, first, archived }, (await store.LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task MovingAnArchivedTaskToTheTopShouldReportTheTaskAndReason()
    {
        WorkTaskRecord archived = Record("Archived", isArchived: true);
        var manager = new WorkTaskManager([Record("Active"), archived]);

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => manager.MoveToTopAsync(archived.Id));

        Assert.AreEqual($"Cannot move work task {archived.Id} to top: the task is archived.", error.Message);
    }

    [TestMethod]
    public async Task MovingTheTopTaskShouldNotWrite()
    {
        (CodingChatRoomPaths paths, WorkTaskStore store) = CreateStore();
        WorkTaskRecord first = Record("First");
        var manager = new WorkTaskManager([first], store);

        await manager.MoveToTopAsync(first.Id);

        Assert.IsFalse(File.Exists(paths.WorkTasksFile.FullName));
    }

    [TestMethod]
    public async Task ArchivingShouldPersistTheEffectiveConfigurationWithTheOriginalIdentity()
    {
        (_, WorkTaskStore store) = CreateStore();
        WorkTaskRecord first = Record("First");
        WorkTaskRecord second = Record("Second");
        WorkTaskRecord archived = Record("Already archived", isArchived: true);
        var manager = new WorkTaskManager([first, second, archived], store);

        await manager.ArchiveAsync(second.Id, "workspace", "provider/model", ReasoningEffort.High);

        var expected = new WorkTaskRecord(second.Id, second.DisplayName, "workspace", "provider/model", ReasoningEffort.High,
            IsArchived: true);
        CollectionAssert.AreEqual(new[] { first, archived, expected }, (await store.LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task RestoringShouldMoveToTheTopWithTheEffectiveConfigurationAndOriginalIdentity()
    {
        WorkTaskRecord first = Record("First");
        WorkTaskRecord archived = new(Guid.NewGuid(), "Archived", "old-workspace", "old/model", null, true);
        var manager = new WorkTaskManager([first, archived]);

        WorkTaskRecord restored = await manager.RestoreAsync(archived.Id, "new-workspace", "new/model", ReasoningEffort.High);

        var expected = new WorkTaskRecord(archived.Id, archived.DisplayName, "new-workspace", "new/model", ReasoningEffort.High);
        CollectionAssert.AreEqual(new[] { expected, first }, manager.Records.ToArray());
        Assert.AreEqual(expected, restored);
    }

    [TestMethod]
    public async Task RestoringAnArchivedTaskShouldPreserveItsSavedAgent()
    {
        WorkTaskRecord task = Record("Task");
        var manager = new WorkTaskManager([task, Record("Other")]);
        var workTaskAgent = new WorkTaskAgent { Description = "Saved" };
        await manager.UpdateWorkTaskAgentAsync(task.Id, workTaskAgent);
        workTaskAgent.Description = "Draft";

        await manager.ArchiveAsync(task.Id, null, null, null);
        var restored = await manager.RestoreAsync(task.Id, null, null, null);

        Assert.AreEqual("Saved", restored.WorkTaskAgent?.Description);
    }

    [TestMethod]
    public async Task ClearingAllFieldsShouldRemoveTheAgent()
    {
        var task = Record("Task") with { WorkTaskAgent = new WorkTaskAgent { Name = "Reviewer" } };
        var manager = new WorkTaskManager([task]);

        await manager.UpdateWorkTaskAgentAsync(task.Id, new WorkTaskAgent { Name = "", SystemPrompt = "  " });

        Assert.IsNull(manager.Records.Single().WorkTaskAgent);
    }

    [TestMethod]
    public async Task LastActiveTaskCannotBeArchived()
    {
        WorkTaskRecord last = Record("Last");
        var manager = new WorkTaskManager([last]);

        InvalidOperationException exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => manager.ArchiveAsync(last.Id, null, null, null));

        StringAssert.Contains(exception.Message, $"archive work task {last.Id}");
        Assert.IsFalse(manager.CanRemove(last.Id));
    }

    [TestMethod]
    public async Task LastActiveTaskCannotBeDeletedEvenWithArchivedTasks()
    {
        WorkTaskRecord last = Record("Last");
        var manager = new WorkTaskManager([last, Record("Archived", isArchived: true)]);

        InvalidOperationException exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => manager.DeleteAsync(last.Id));

        StringAssert.Contains(exception.Message, $"delete work task {last.Id}");
        Assert.AreEqual(last, manager.Find(last.Id));
    }

    [TestMethod]
    public async Task ConfigurationUpdateQueuedAfterArchiveShouldNotChangeTheArchivedRecord()
    {
        (_, WorkTaskStore store) = CreateStore();
        WorkTaskRecord first = Record("First");
        WorkTaskRecord second = Record("Second");
        var manager = new WorkTaskManager([first, second], store);

        Task<WorkTaskRecord> archive = manager.ArchiveAsync(second.Id, null, null, null);
        Task update = manager.UpdateConfigurationAsync(second.Id, "workspace", "provider/model", ReasoningEffort.High);
        await Task.WhenAll(archive, update);

        CollectionAssert.AreEqual(new[] { first, second with { IsArchived = true } }, (await store.LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task ConfigurationUpdateQueuedAfterRenameShouldPreserveTheNewName()
    {
        (_, WorkTaskStore store) = CreateStore();
        WorkTaskRecord original = Record("Original");
        var manager = new WorkTaskManager([original], store);

        Task<WorkTaskRecord> rename = manager.RenameAsync(original.Id, "Renamed");
        Task update = manager.UpdateConfigurationAsync(original.Id, "workspace", "provider/model", ReasoningEffort.High);
        await Task.WhenAll(rename, update);

        var expected = new WorkTaskRecord(original.Id, "Renamed", "workspace", "provider/model", ReasoningEffort.High);
        Assert.AreEqual(expected, (await store.LoadAsync()).Single());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConfigurationUpdateQueuedAfterDeleteShouldNotRecreateTheRecord(bool isArchived)
    {
        (_, WorkTaskStore store) = CreateStore();
        WorkTaskRecord remaining = Record("Remaining");
        WorkTaskRecord removed = Record("Removed", isArchived);
        var manager = new WorkTaskManager([remaining, removed], store);

        Assert.IsTrue(manager.CanRemove(removed.Id));
        Task delete = manager.DeleteAsync(removed.Id);
        Task update = manager.UpdateConfigurationAsync(removed.Id, "workspace", "provider/model", ReasoningEffort.High);
        await Task.WhenAll(delete, update);

        Assert.AreEqual(remaining, (await store.LoadAsync()).Single());
    }

    [TestMethod]
    public async Task FailedSaveShouldLeaveTheCommittedSnapshotUnchanged()
    {
        (CodingChatRoomPaths paths, WorkTaskStore store) = CreateStore();
        await File.WriteAllTextAsync(paths.RootDirectory, "Not a directory");
        WorkTaskRecord original = Record("Original");
        var manager = new WorkTaskManager([original], store);
        IReadOnlyList<WorkTaskRecord> committed = manager.Records;

        await Assert.ThrowsAsync<IOException>(() => manager.RenameAsync(original.Id, "Not committed"));

        Assert.AreSame(committed, manager.Records);
    }

    private static WorkTaskRecord Record(string name, bool isArchived = false)
        => new(Guid.NewGuid(), name, null, null, null, isArchived);

    private static (CodingChatRoomPaths Paths, WorkTaskStore Store) CreateStore()
    {
        CodingChatRoomPaths paths = CodingChatRoomPaths.Create(Path.Join(Path.GetTempPath(), $"CodingChatRoom.WorkTasks.{Guid.NewGuid():N}"));
        return (paths, new WorkTaskStore(paths));
    }
}
