using System.Collections.Specialized;
using AgentLib.Tools;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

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

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ChangesRemainAcrossSessionsUntilClearIsClickedAsync()
    {
        const string configuration = """{"PrimaryModel":"demo","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline-test","ModelDefinitions":[{"ModelName":"demo","ModelId":"demo","Provider":"openai"}]}]}""";
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, configuration);
        var runtime = session.Model.ActiveWorkTask.Runtime!;
        string path = Path.Join(session.DirectoryPath, "workspace", "src", "ChatView.xaml");
        IWorkspaceFileChangeRecorder recorder = runtime.CodingAgent.FileChangeRecorder;
        recorder.RecordModified(path, [new FileTextChange("original line", "updated line")]);
        await runtime.Controller.CreateNewSessionAsync();
        Dispatcher.UIThread.RunJobs();

        var changes = session.Window.GetVisualDescendants().OfType<Expander>().Single(e => e.Classes.Contains("WorkspaceChanges"));
        session.Window.Width = 1440;
        session.Window.Height = 900;
        session.Capture("workspace-changes-collapsed");
        session.Click(changes.GetVisualDescendants().OfType<ToggleButton>().First());
        session.Window.UpdateLayout();
        var subtitles = changes.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToArray();
        Assert.IsTrue(subtitles.Any(t => t.Text == @"src\ChatView.xaml"));
        Assert.IsTrue(subtitles.Any(t => t.Text == path));
        var file = changes.GetVisualDescendants().OfType<DeferredExpander>().Single();
        file.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        session.Window.UpdateLayout();

        var diffLines = file.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && t.Text is "original line" or "updated line")
            .Select(t => t.Text).ToArray();
        CollectionAssert.AreEqual(new[] { "original line", "updated line" }, diffLines);
        session.Capture("workspace-changes-expanded-single");

        file.IsExpanded = false;
        recorder.RecordCreated(Path.Join(session.DirectoryPath, "Views", "WorkspaceChangesView.axaml"), "New view");
        recorder.RecordDeleted(Path.Join(session.DirectoryPath, "Styles", "LegacyStyle.axaml"), "Old style");
        session.Capture("workspace-changes-expanded-multiple");

        var clear = changes.GetVisualDescendants().OfType<Button>().Single(b => b.Command == session.Model.ChatViewModel.ClearWorkspaceChangesCommand);
        session.Click(clear);
        Assert.IsEmpty(session.Model.ChatViewModel.ChangedFiles!);
        Assert.IsEmpty(runtime.CodingAgent.FileChangeRecorder.GetSnapshot());
    }

    [TestMethod]
    public void ManualResetAndNextWriteBeforeRefreshShowOnlyNewChanges()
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
