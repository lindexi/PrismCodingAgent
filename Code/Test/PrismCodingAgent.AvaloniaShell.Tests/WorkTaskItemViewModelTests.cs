using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class WorkTaskItemViewModelTests
{
    [TestMethod]
    public async Task RenameWithoutSearchNotifiesOnlyTheNameAndKeepsTheList()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("first");
        var item = shell.ActiveWorkTask;
        var changes = new List<string?>();
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        shell.FilteredWorkTasks.CollectionChanged += (_, _) => changes.Add("collection");

        await new ShellMcpTools(shell.Application, null).RenameWorkTaskAsync(item.Id, "renamed", CancellationToken.None);

        CollectionAssert.AreEqual(new[] { nameof(item.DisplayName) }, changes);
        Assert.AreEqual("renamed", item.DisplayName);
    }

    [TestMethod]
    public async Task DraftAndReasoningChangesDoNotRefreshTaskOrSearch()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("first");
        var item = shell.ActiveWorkTask;
        shell.WorkTaskSearchText = "first";
        var changes = new List<string?>();
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        shell.FilteredWorkTasks.CollectionChanged += (_, _) => changes.Add("collection");

        item.Chat.InputText = "draft";
        await item.WorkTask.SetReasoningEffortAsync(ReasoningEffort.High);

        Assert.IsEmpty(changes);
        Assert.AreEqual(ReasoningEffort.High, item.Chat.SelectedReasoningEffort?.Value);
    }

    [TestMethod]
    public async Task WorkspaceDraftTracksAppliedPathAndSurvivesFailedChanges()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("first");
        var item = shell.ActiveWorkTask;
        var directory = Directory.CreateTempSubdirectory();
        var mcp = new ShellMcpTools(shell.Application, null);
        await mcp.SetWorkTaskWorkspaceAsync(item.Id, Path.Join(directory.FullName, "."), CancellationToken.None);
        Assert.AreEqual(item.Chat.NextRunWorkspacePath, item.Chat.WorkspaceInput);

        var missing = Path.Join(directory.FullName, "missing");
        item.Chat.WorkspaceInput = missing;
        await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() => item.Chat.ChangeWorkspaceAsync(missing));
        Assert.AreEqual(missing, item.Chat.WorkspaceInput);
        Assert.AreEqual(directory.FullName, item.Chat.NextRunWorkspacePath);
        Assert.IsFalse(item.IsWorking);

        await mcp.SetWorkTaskWorkspaceAsync(item.Id, "", CancellationToken.None);
        Assert.AreEqual(string.Empty, item.Chat.WorkspaceInput);
    }

    [TestMethod]
    public async Task SearchTracksWorkspaceAndNameChanges()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("first");
        var item = shell.ActiveWorkTask;
        var directory = Directory.CreateTempSubdirectory();
        shell.WorkTaskSearchText = directory.Name;
        await item.Chat.ChangeWorkspaceAsync(directory.FullName);
        Assert.AreSame(item, shell.FilteredWorkTasks.Single());

        shell.WorkTaskSearchText = "renamed";
        await item.WorkTask.RenameAsync("renamed");
        Assert.AreSame(item, shell.FilteredWorkTasks.Single());
    }

    [TestMethod]
    public async Task OnlyRestoredViewReceivesNameChanges()
    {
        await using var shell = await WorkTaskTestHost.CreateShellAsync("first", "second");
        var old = shell.WorkTasks[1];
        var task = old.WorkTask;
        await task.ArchiveAsync();
        var changes = new List<string?>();
        old.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        shell.WorkTaskSearchText = "archived";
        await task.RenameAsync("archived");
        Assert.AreEqual(task.Id, shell.FilteredArchivedWorkTasks.Single().Id);
        await task.RestoreAsync();
        var restored = shell.FilteredWorkTasks.Single();
        restored.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        await task.RenameAsync("restored");

        CollectionAssert.AreEqual(new[] { nameof(WorkTaskItemViewModel.DisplayName) }, changes);
        Assert.AreEqual("restored", restored.DisplayName);
        Assert.IsEmpty(shell.FilteredWorkTasks);
    }
}
