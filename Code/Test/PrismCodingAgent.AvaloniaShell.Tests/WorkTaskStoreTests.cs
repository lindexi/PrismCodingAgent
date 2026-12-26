using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class WorkTaskStoreTests
{
    [TestMethod]
    public void WorkTasksFileShouldUseApplicationRootDirectory()
    {
        string rootDirectory = CreateRootDirectory();
        CodingChatRoomPaths paths = CodingChatRoomPaths.Create(rootDirectory);

        Assert.AreEqual(Path.Join(Path.GetFullPath(rootDirectory), "WorkTasks.json"), paths.WorkTasksFile.FullName);
    }

    [TestMethod]
    public async Task SavingAndLoadingShouldPreserveAllTaskMetadata()
    {
        CodingChatRoomPaths paths = CodingChatRoomPaths.Create(CreateRootDirectory());
        var store = new WorkTaskStore(paths);
        Guid id = Guid.NewGuid();
        var record = new WorkTaskInfo
        {
            Id = id,
            DisplayName = "Long running task",
            WorkspacePath = Path.GetFullPath(paths.RootDirectory),
            ModelReference = "test-provider/test-model",
            ReasoningEffort = ReasoningEffort.High,
            IsArchived = true,
            WorkTaskAgent = new WorkTaskAgentInfo { Name = "Reviewer", Description = "Reviews", SystemPrompt = "First\nSecond" },
        };

        await store.SaveAsync([record]);
        var loaded = await store.LoadAsync();

        Assert.AreEqual(record, loaded.Single());
    }

    [TestMethod]
    public async Task LoadingLegacyTasksShouldAssignStableUniqueIds()
    {
        CodingChatRoomPaths paths = CodingChatRoomPaths.Create(CreateRootDirectory());
        paths.EnsureDirectories();
        await File.WriteAllTextAsync(paths.WorkTasksFile.FullName,
            """
            [
              { "DisplayName": "First" },
              { "DisplayName": "Second" }
            ]
            """);
        var store = new WorkTaskStore(paths);

        var firstLoad = await store.LoadAsync();
        Assert.IsNotNull(store.LastRecoveryInfo);
        WorkTaskRecoveryInfo recoveryInfo = store.LastRecoveryInfo;
        var secondLoad = await store.LoadAsync();

        CollectionAssert.AreEqual(firstLoad.Select(task => task.Id).ToArray(), secondLoad.Select(task => task.Id).ToArray());
        Assert.AreEqual(2, recoveryInfo.AssignedMissingIdCount);
        Assert.IsNull(firstLoad[0].WorkTaskAgent);
    }

    [TestMethod]
    public async Task LoadingDuplicateNonEmptyTaskIdsShouldRepairConflictAndKeepActiveTaskAssociation()
    {
        CodingChatRoomPaths paths = CodingChatRoomPaths.Create(CreateRootDirectory());
        paths.EnsureDirectories();
        Guid duplicateId = Guid.NewGuid();
        await File.WriteAllTextAsync(paths.WorkTasksFile.FullName,
            $$"""
            [
              { "Id": "{{duplicateId}}", "DisplayName": "Archived", "IsArchived": true },
              { "Id": "{{duplicateId}}", "DisplayName": "Active" }
            ]
            """);
        var store = new WorkTaskStore(paths);

        var loaded = await store.LoadAsync();
        Assert.IsNotNull(store.LastRecoveryInfo);
        WorkTaskRecoveryInfo recoveryInfo = store.LastRecoveryInfo;

        Assert.AreEqual(duplicateId, loaded.Single(task => !task.IsArchived).Id);
        Assert.AreNotEqual(duplicateId, loaded.Single(task => task.IsArchived).Id);
        Assert.AreEqual(1, recoveryInfo.ReassignedDuplicateIdCount);
        Assert.IsTrue(File.Exists(recoveryInfo.BackupFilePath));
    }

    [TestMethod]
    public async Task LoadingWhenFileDoesNotExistShouldReturnEmptyList()
    {
        var store = new WorkTaskStore(CodingChatRoomPaths.Create(CreateRootDirectory()));

        var loaded = await store.LoadAsync();

        Assert.IsEmpty(loaded);
    }

    [TestMethod]
    public async Task CancelledSaveShouldPreserveTheOriginalFile()
    {
        CodingChatRoomPaths paths = CodingChatRoomPaths.Create(CreateRootDirectory());
        var store = new WorkTaskStore(paths);
        var original = new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = "Original" };
        await store.SaveAsync([original]);
        byte[] originalBytes = await File.ReadAllBytesAsync(paths.WorkTasksFile.FullName);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            store.SaveAsync([original with { DisplayName = "Replacement" }], cancellation.Token));

        CollectionAssert.AreEqual(originalBytes, await File.ReadAllBytesAsync(paths.WorkTasksFile.FullName));
    }

    private static string CreateRootDirectory()
        => Path.Join(Path.GetTempPath(), $"CodingChatRoom.WorkTasks.{Guid.NewGuid():N}");
}
