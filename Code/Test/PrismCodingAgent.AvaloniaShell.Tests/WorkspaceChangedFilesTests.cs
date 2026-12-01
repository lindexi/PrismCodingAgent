using System.Collections.Specialized;
using AgentLib.Tools;
using Avalonia.Threading;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class WorkspaceChangedFilesTests
{
    [TestMethod]
    public void NewRecordsUpdateTheExistingListInMostRecentOrder()
    {
        string workspace = Path.GetTempPath();
        var source = new WorkspaceFileChangeRecorder();
        using var projection = new WorkspaceChangedFilesProjection(source);
        IWorkspaceFileChangeRecorder recorder = source;
        var updates = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)projection.Changes).CollectionChanged += (_, args) => updates.Add(args.Action);
        string first = Path.Join(workspace, "first.txt");
        string second = Path.Join(workspace, "second.txt");
        recorder.RecordCreated(first, "before");
        Assert.IsEmpty(projection.Changes);
        Dispatcher.UIThread.RunJobs();

        recorder.RecordCreated(second, "other");
        string modifiedPath = OperatingSystem.IsWindows() ? Path.Join(workspace, "FIRST.txt") : first;
        recorder.RecordModified(modifiedPath, [new FileTextChange("before", "after")]);

        Dispatcher.UIThread.RunJobs();

        CollectionAssert.AreEqual(new[] { modifiedPath, second }, projection.Changes.Select(change => change.FilePath).ToArray());
        Assert.IsInstanceOfType<WorkspaceFileChangeRecorder.Modified>(projection.Changes[0]);
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Add,
            NotifyCollectionChangedAction.Replace, NotifyCollectionChangedAction.Move }, updates);
    }

    [TestMethod]
    public void ResetAndNextWriteBeforeRefreshShowOnlyTheLatestTurn()
    {
        string workspace = Path.GetTempPath();
        string previous = Path.Join(workspace, "previous.txt");
        string current = Path.Join(workspace, "current.txt");
        var source = new WorkspaceFileChangeRecorder();
        IWorkspaceFileChangeRecorder recorder = source;
        using var projection = new WorkspaceChangedFilesProjection(source);
        recorder.RecordCreated(previous, "previous turn");
        Dispatcher.UIThread.RunJobs();

        projection.Reset();
        recorder.RecordCreated(current, "current turn");
        Dispatcher.UIThread.RunJobs();

        Assert.AreEqual(new WorkspaceFileChangeRecorder.Created(current, "current turn"), projection.Changes.Single());
    }
}
