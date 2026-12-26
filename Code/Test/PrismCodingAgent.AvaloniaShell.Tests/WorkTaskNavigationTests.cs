using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class WorkTaskNavigationTests
{
    [TestMethod]
    public async Task RestoredTaskShouldRejectOperationsFromThePreviousChat()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First", "Second");
        var task = shell.ActiveWorkTask.WorkTask;
        var previous = shell.ChatViewModel;
        previous.InputText = "old draft";
        await task.ArchiveAsync();
        await task.RestoreAsync();

        var restored = shell.WorkTasks.Single(view => view.Id == task.Id);
        Assert.AreSame(task, restored.WorkTask);
        Assert.AreNotSame(previous, restored.Chat);
        Assert.IsFalse(previous.SendCommand.CanExecute(null));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => previous.SendMessageAsync([]));
        previous.SelectedReasoningEffort = previous.AvailableReasoningEfforts.Last();
        Assert.IsNull(restored.Chat.RunOptions.ReasoningEffort);
        Assert.AreEqual(string.Empty, restored.Chat.InputText);
    }

    [TestMethod]
    public void OpeningArchiveShouldShowArchiveInsteadOfChat()
    {
        var shell = new MainViewModel();

        shell.OpenArchiveCommand.Execute(null);

        Assert.IsTrue(shell.IsArchiveOpen);
    }

    [TestMethod]
    public void ReturningFromArchiveShouldShowChat()
    {
        var shell = new MainViewModel();
        shell.OpenArchiveCommand.Execute(null);

        shell.CloseHistoryCommand.Execute(null);

        Assert.IsTrue(shell.IsChatOpen);
    }

    [TestMethod]
    public void EditingTaskNameShouldNotCommitUntilConfirmed()
    {
        var shell = new MainViewModel();
        var task = shell.ActiveWorkTask;
        string original = task.DisplayName;
        shell.RenameWorkTaskCommand.Execute(task);
        task.EditedDisplayName = "New task";
        Assert.AreEqual(original, task.DisplayName);
    }

    [TestMethod]
    public async Task ConfirmingTaskNameShouldSaveTrimmedName()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First");
        var task = shell.ActiveWorkTask;
        shell.RenameWorkTaskCommand.Execute(task);
        task.EditedDisplayName = "  New task  ";

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.SaveWorkTaskNameCommand).ExecuteAsync(task);

        Assert.AreEqual("New task", task.DisplayName);
    }

    [TestMethod]
    public void EditingTaskNameShouldRefreshConfirmCommandState()
    {
        var shell = new MainViewModel();
        var task = shell.ActiveWorkTask;
        shell.RenameWorkTaskCommand.Execute(task);
        task.EditedDisplayName = string.Empty;
        int stateChangeCount = 0;
        shell.SaveWorkTaskNameCommand.CanExecuteChanged += (_, _) => stateChangeCount++;

        task.EditedDisplayName = "New task";

        Assert.AreEqual(1, stateChangeCount);
    }

    [TestMethod]
    public async Task ConfirmingTaskNameShouldCloseEditor()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First");
        var task = shell.ActiveWorkTask;
        shell.RenameWorkTaskCommand.Execute(task);

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.SaveWorkTaskNameCommand).ExecuteAsync(task);

        Assert.IsFalse(task.IsEditing);
    }

    [TestMethod]
    public void EmptyTaskNameShouldKeepEditorOpen()
    {
        var shell = new MainViewModel();
        shell.RenameWorkTaskCommand.Execute(shell.ActiveWorkTask);
        shell.ActiveWorkTask.EditedDisplayName = " ";
        shell.SaveWorkTaskNameCommand.Execute(shell.ActiveWorkTask);
        Assert.IsTrue(shell.ActiveWorkTask.IsEditing);
    }

    private static WorkTaskItemViewModel CreateTask(string name) =>
        new(new() { Id = Guid.NewGuid(), DisplayName = name }, new ChatViewModel(), new SessionListViewModel());

    [TestMethod]
    public async Task SavingAnotherTaskShouldNotCommitTheOriginalAgentDraft()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("Original", "Other");
        var original = shell.WorkTasks[0];
        var other = shell.WorkTasks[1];
        var save = (SimpleAsyncCommand<WorkTaskItemViewModel>)shell.SaveWorkTaskAgentCommand;
        original.EditedWorkTaskAgent.Name = "Saved";
        await save.ExecuteAsync(original);
        original.EditedWorkTaskAgent.Name = "Draft";

        shell.ActivateWorkTaskCommand.Execute(other);
        shell.ActiveWorkTask.EditedWorkTaskAgent.Name = "Another agent";
        await save.ExecuteAsync(other);

        Assert.AreEqual("Saved", shell.Application.Find(original.Id)?.Info.WorkTaskAgent?.Name);
    }

    [TestMethod]
    public void SwitchingTasksShouldPreserveTheOriginalDraft()
    {
        var original = CreateTask("Original");
        var other = CreateTask("Other");
        var shell = MainViewModel.CreateForTests(original, other);
        original.Chat.InputText = "original draft";

        shell.ActivateWorkTaskCommand.Execute(other);
        shell.ChatViewModel.InputText = "other draft";
        shell.ActivateWorkTaskCommand.Execute(original);

        Assert.AreEqual("original draft", shell.ChatViewModel.InputText);
    }

    [TestMethod]
    public void OpeningTaskHistoryShouldSearchByTaskId()
    {
        var shell = new MainViewModel();

        shell.OpenTaskHistoryCommand.Execute(null);

        Assert.AreEqual(shell.ActiveWorkTask.Id.ToString(), shell.SessionListViewModel.SearchText);
    }

    [TestMethod]
    public async Task RenamingTaskShouldNotRenameItsSession()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("First");
        var task = shell.ActiveWorkTask;
        string title = task.Chat.CurrentSessionTitle;
        shell.RenameWorkTaskCommand.Execute(task);
        task.EditedDisplayName = "Independent task name";

        await ((SimpleAsyncCommand<WorkTaskItemViewModel>)shell.SaveWorkTaskNameCommand).ExecuteAsync(task);

        Assert.AreEqual(("Independent task name", title), (task.DisplayName, task.Chat.CurrentSessionTitle));
    }

    [TestMethod]
    public void SwitchingTasksShouldProjectTheSelectedChatInstance()
    {
        var first = CreateTask("First");
        var other = CreateTask("Other");
        var shell = MainViewModel.CreateForTests(first, other);

        shell.ActivateWorkTaskCommand.Execute(other);

        Assert.AreSame(other.Chat, shell.ChatViewModel);
    }
}
