using AgentLib;
using AgentLib.Coding.Applications;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class CodingAgentApplicationTests
{
    private readonly CodingChatRoomPaths _paths = CodingChatRoomPaths.Create(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
    private Task<CodingAgentApplication> OpenAsync() => CodingAgentApplication.OpenAsync(_paths, new Dispatcher());
    private Task<IReadOnlyList<WorkTaskInfo>> LoadAsync() => new WorkTaskStore(_paths).LoadAsync();

    [TestMethod]
    public async Task InitialRecordsShouldBeAReadOnlySnapshotWithActiveTasksFirst()
    {
        var archived = new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = "Archived", IsArchived = true };
        var first = new WorkTaskInfo { Id = Guid.NewGuid(), DisplayName = "First" };
        await new WorkTaskStore(_paths).SaveAsync([archived, first]);
        await using var app = await OpenAsync();
        var original = ((ICodingAgentApplication)app).WorkTasks;
        await app.CreateWorkTaskAsync();
        CollectionAssert.AreEqual(new[] { first, archived }, original.Select(task => task.Info).ToArray());
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<CodingAgentWorkTask>)app.WorkTasks).RemoveAt(0));
    }

    [TestMethod]
    public async Task CreateAndRenameShouldPersistTheNewTaskAtTheTopWithTheSameId()
    {
        await using var app = await OpenAsync();
        var existing = app.WorkTasks.Single();
        var created = await app.CreateWorkTaskAsync("New task");
        var before = created.Info;
        await created.RenameAsync("  Renamed  ");
        Assert.AreNotEqual(Guid.Empty, created.Id);
        Assert.AreEqual(before with { DisplayName = "Renamed" }, created.Info);
        CollectionAssert.AreEqual(new[] { created.Info, existing.Info }, (await LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task MovingAnActiveTaskToTheTopShouldPersistTheNewOrder()
    {
        await using var app = await OpenAsync();
        var first = app.WorkTasks.Single();
        var second = await app.CreateWorkTaskAsync();
        var archived = await app.CreateWorkTaskAsync();
        await archived.ArchiveAsync();
        await app.MoveToTopAsync(first);
        CollectionAssert.AreEqual(new[] { first.Info, second.Info, archived.Info }, (await LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task MovingAnArchivedTaskToTheTopShouldReportTheTaskAndReason()
    {
        await using var app = await OpenAsync();
        var archived = await app.CreateWorkTaskAsync();
        await archived.ArchiveAsync();
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.MoveToTopAsync(archived));
        Assert.AreEqual($"Cannot move work task {archived.Id} to top: the task is archived.", error.Message);
    }

    [TestMethod]
    public async Task MovingTheTopTaskShouldNotWrite()
    {
        await using var app = await OpenAsync();
        File.Delete(_paths.WorkTasksFile.FullName);
        await app.MoveToTopAsync(app.WorkTasks[0]);
        Assert.IsFalse(File.Exists(_paths.WorkTasksFile.FullName));
    }

    [TestMethod]
    public async Task ArchivingShouldPersistTheEffectiveConfigurationWithTheOriginalIdentity()
    {
        await using var app = await OpenAsync();
        var first = app.WorkTasks.Single();
        var second = await app.CreateWorkTaskAsync();
        var archived = await app.CreateWorkTaskAsync();
        await archived.ArchiveAsync();
        var runtime = second.RequireRuntime();
        await second.ChangeWorkspaceAsync(_paths.RootDirectory, CancellationToken.None);
        await second.SetReasoningEffortAsync(ReasoningEffort.High);
        var expected = second.Info with { WorkspacePath = runtime.WorkspaceController.NextRunWorkspacePath,
            ReasoningEffort = ReasoningEffort.High, LastSessionId = runtime.LastSessionId, IsArchived = true };
        await second.ArchiveAsync();
        CollectionAssert.AreEqual(new[] { first.Info, archived.Info, expected }, (await LoadAsync()).ToArray());
    }

    [TestMethod]
    public async Task RestoringShouldMoveToTheTopWithTheEffectiveConfigurationAndOriginalIdentity()
    {
        await using var app = await OpenAsync();
        var task = app.WorkTasks.Single();
        var other = await app.CreateWorkTaskAsync();
        var runtime = task.RequireRuntime();
        runtime.RunOptions.ReasoningEffort = ReasoningEffort.High;
        await task.ArchiveAsync();
        Assert.IsNull(await task.GetStateAsync());
        var expected = task.Info with { IsArchived = false };
        await task.RestoreAsync();
        CollectionAssert.AreEqual(new[] { task, other }, app.WorkTasks.ToArray());
        Assert.AreSame(task, ((ICodingAgentApplication)app).WorkTasks[0]);
        Assert.AreNotSame(runtime, task.Runtime);
        Assert.AreEqual(expected, task.Info);
        Assert.AreEqual(ReasoningEffort.High, task.RequireRuntime().RunOptions.ReasoningEffort);
    }

    [TestMethod]
    public async Task RestoringAnArchivedTaskShouldPreserveItsSavedAgent()
    {
        await using var app = await OpenAsync();
        var task = await app.CreateWorkTaskAsync();
        var agent = new WorkTaskAgentInfo { Description = "Saved", SystemPrompt = "Review" };
        await task.SaveAgentAsync(agent);
        agent.Description = "Draft";
        ((ICodingAgentWorkTask)task).Info.WorkTaskAgent!.SystemPrompt = "External";
        await task.ArchiveAsync();
        await task.RestoreAsync();
        Assert.AreEqual(new WorkTaskAgentInfo { Description = "Saved", SystemPrompt = "Review" }, task.Info.WorkTaskAgent);
    }

    [TestMethod]
    public async Task ClearingAllFieldsShouldRemoveTheAgent()
    {
        await using var app = await OpenAsync();
        var task = app.WorkTasks.Single();
        await task.SaveAgentAsync(new() { Name = "Reviewer" });
        await task.SaveAgentAsync(new() { Name = "", SystemPrompt = "  " });
        Assert.IsNull(task.Info.WorkTaskAgent);
    }

    [TestMethod]
    public async Task LastActiveTaskCannotBeArchived()
    {
        await using var app = await OpenAsync();
        var last = app.WorkTasks.Single();
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(last.ArchiveAsync);
        StringAssert.Contains(error.Message, $"archive work task {last.Id}");
        Assert.IsFalse(app.CanRemove(last));
    }

    [TestMethod]
    public async Task LastActiveTaskCannotBeDeletedEvenWithArchivedTasks()
    {
        await using var app = await OpenAsync();
        var last = app.WorkTasks.Single();
        await (await app.CreateWorkTaskAsync()).ArchiveAsync();
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => app.DeleteAsync(last));
        StringAssert.Contains(error.Message, $"delete work task {last.Id}");
        Assert.AreSame(last, app.Find(last.Id));
    }

    [TestMethod]
    public async Task ConfigurationUpdateQueuedAfterArchiveShouldNotChangeTheArchivedRecord()
    {
        await using var app = await OpenAsync();
        var task = await app.CreateWorkTaskAsync();
        var runtime = task.RequireRuntime();
        var archive = task.ArchiveAsync();
        runtime.RunOptions.ReasoningEffort = ReasoningEffort.High;
        await archive;
        var saved = (await LoadAsync()).Single(item => item.Id == task.Id);
        Assert.IsTrue(saved.IsArchived);
        Assert.IsNull(saved.ReasoningEffort);
    }

    [TestMethod]
    public async Task ConfigurationUpdateQueuedAfterRenameShouldPreserveTheNewName()
    {
        await using var app = await OpenAsync();
        var task = app.WorkTasks.Single();
        var rename = task.RenameAsync("Renamed");
        var update = task.SetReasoningEffortAsync(ReasoningEffort.High);
        await Task.WhenAll(rename, update);
        var saved = (await LoadAsync()).Single();
        Assert.AreEqual(("Renamed", ReasoningEffort.High), (saved.DisplayName, saved.ReasoningEffort));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConfigurationUpdateQueuedAfterDeleteShouldNotRecreateTheRecord(bool isArchived)
    {
        await using var app = await OpenAsync();
        var remaining = app.WorkTasks.Single();
        var removed = await app.CreateWorkTaskAsync();
        var runtime = removed.RequireRuntime();
        if (isArchived) await removed.ArchiveAsync();
        Assert.IsTrue(app.CanRemove(removed));
        var delete = app.DeleteAsync(removed);
        runtime.RunOptions.ReasoningEffort = ReasoningEffort.High;
        await delete;
        Assert.AreEqual(remaining.Info, (await LoadAsync()).Single());
    }

    [TestMethod]
    public async Task FailedSaveShouldLeaveTheCommittedSnapshotUnchanged()
    {
        await using var app = await OpenAsync();
        var task = app.WorkTasks.Single();
        await task.RenameAsync("Original");
        Directory.Move(_paths.RootDirectory, _paths.RootDirectory + "-saved");
        await File.WriteAllTextAsync(_paths.RootDirectory, "Not a directory");
        var committed = app.WorkTasks;
        await Assert.ThrowsAsync<IOException>(() => task.RenameAsync("Not committed"));
        Assert.AreSame(committed, app.WorkTasks);
        Assert.AreEqual("Original", task.Info.DisplayName);
    }

    [TestMethod]
    public async Task ArchivedHistoryShouldRemainReadableOnlyByItsOwner()
    {
        await using var app = await OpenAsync();
        var other = app.WorkTasks.Single();
        var task = await app.CreateWorkTaskAsync();
        var runtime = task.RequireRuntime();
        await runtime.ChatManager.AppendMessageAsync(new CopilotChatMessage(ChatRole.User, "saved question"));
        var session = runtime.ChatManager.SelectedSession;
        await runtime.Controller.SaveSessionAsync(session);
        await task.ArchiveAsync();
        Assert.AreEqual(session.SessionId, (await task.GetSessionsAsync()).Single().SessionId);
        Assert.AreEqual("saved question", (await task.GetMessagesAsync(session.SessionId)).Last().Content);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => other.GetMessagesAsync(session.SessionId));
    }

    [TestMethod]
    public async Task FailingObserverShouldNotInvalidateCommittedTaskOrBlockOtherObservers()
    {
        await using var app = await OpenAsync();
        Exception? reported = null;
        CodingAgentWorkTask? observed = null;
        var failure = new InvalidOperationException("Observer failed");
        app.ObserverFailed += (_, error) => reported = error;
        app.CollectionChanged += (_, _) => throw failure;
        app.CollectionChanged += (_, _) => observed = app.WorkTasks[0];

        var created = await app.CreateWorkTaskAsync("Created");

        Assert.AreSame(failure, reported);
        Assert.AreSame(created, observed);
        Assert.IsNotNull(created.Runtime);
        Assert.AreEqual(created.Info, (await LoadAsync())[0]);
    }

    [TestMethod]
    public async Task ArchiveAndRestoreShouldNotifyWithPublishedDirectoryAndRuntime()
    {
        await using var app = await OpenAsync();
        var task = await app.CreateWorkTaskAsync();
        var observations = new List<(bool Archived, bool HasRuntime, bool First)>();
        task.PropertyChanged += (_, _) => observations.Add((task.Info.IsArchived, task.Runtime is not null, app.WorkTasks[0] == task));

        await task.ArchiveAsync();
        await task.RestoreAsync();

        CollectionAssert.AreEqual(new[] { (true, false, false), (false, true, true) }, observations);
    }

    [TestMethod]
    public async Task SavingGlobalModelsShouldPublishEveryTaskBeforeNotifyingViews()
    {
        await using var app = await OpenAsync();
        var original = app.WorkTasks.Single();
        var created = await app.CreateWorkTaskAsync();
        string? otherModel = null;
        created.PropertyChanged += (_, _) => otherModel = original.Info.ModelReference;
        var configuration = new AgentLib.Core.AgentApiManagers.LanguageModelProviders.AgentApiManagerConfiguration
        {
            PrimaryModel = "test/offline",
            OpenAIConfigurationList = [new("https://example.invalid/v1", "offline")
            {
                ModelDefinitions = [new() { Provider = "test", ModelName = "offline", ModelId = "offline" }],
            }],
        };

        await app.SaveSettingsAsync(configuration, new());

        Assert.AreEqual("test/offline", otherModel);
        CollectionAssert.AreEqual(new[] { "test/offline", "test/offline" },
            (await LoadAsync()).Select(record => record.ModelReference).ToArray());
    }

    private sealed class Dispatcher : IMainThreadDispatcher
    {
        public Task InvokeAsync(Func<Task> action) => action();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action) => action();
        public bool CheckAccess() => true;
    }
}
