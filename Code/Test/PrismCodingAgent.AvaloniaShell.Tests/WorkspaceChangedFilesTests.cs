using System.Collections.Specialized;
using AgentLib.Tools;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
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
        var list = changes.GetVisualDescendants().OfType<ScrollViewer>().Single();
        Assert.IsTrue(double.IsNaN(list.Height));
        Assert.IsLessThan(240d, list.Bounds.Height);
        var file = changes.GetVisualDescendants().OfType<DeferredExpander>().Single();
        file.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        session.Window.UpdateLayout();

        var diffLines = file.GetVisualDescendants().OfType<TextBox>()
            .Where(t => t.IsEffectivelyVisible && t.IsReadOnly && t.Text is "original line" or "updated line")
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
    public async Task DraggingHeaderLineResizesTheListAndLeavesTheComposerUsableAsync()
    {
        const string configuration = """{"PrimaryModel":"demo","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline-test","ModelDefinitions":[{"ModelName":"demo","ModelId":"demo","Provider":"openai"}]}]}""";
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, configuration);
        var window = session.Window;
        window.Width = 1440;
        window.Height = 900;
        IWorkspaceFileChangeRecorder recorder = session.Model.ActiveWorkTask.Runtime!.CodingAgent.FileChangeRecorder;
        for (int i = 0; i < 24; i++)
        {
            recorder.RecordCreated(Path.Join(session.DirectoryPath, "src", $"Example{i:00}.cs"), "// Example");
        }
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var view = window.GetVisualDescendants().OfType<WorkspaceChangesView>().Single(v => v.IsEffectivelyVisible);
        var expander = view.FindControl<Expander>("ChangesExpander")!;
        var list = view.FindControl<ScrollViewer>("FileList")!;
        var grip = expander.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("WorkspaceChangesResizeGrip"));
        var arrow = expander.GetVisualDescendants().OfType<PathIcon>().Single(p => p.Classes.Contains("WorkspaceChangesChevron"));
        Assert.IsFalse(expander.IsExpanded);
        session.Click(grip);
        Assert.IsTrue(expander.IsExpanded);
        session.Capture("before-drag");
        Assert.AreEqual(240d, list.Bounds.Height, 1d);

        Point start = CenterInWindow(grip, window);
        Point firstMove = start - new Vector(0, 64);
        Point secondMove = start - new Vector(0, 140);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(firstMove, RawInputModifiers.LeftMouseButton);
        window.UpdateLayout();
        Assert.AreEqual(304d, list.Bounds.Height, 1d);
        Assert.AreEqual(firstMove.Y, CenterInWindow(grip, window).Y, 1d);
        window.MouseMove(firstMove, RawInputModifiers.LeftMouseButton);
        window.UpdateLayout();
        Assert.AreEqual(304d, list.Bounds.Height, 1d);
        window.MouseMove(secondMove, RawInputModifiers.LeftMouseButton);
        window.MouseUp(secondMove, MouseButton.Left);
        session.Capture("after-drag");
        Assert.AreEqual(380d, list.Bounds.Height, 1d);
        Assert.IsTrue(expander.IsExpanded);

        Drag(window, grip, 96);
        Assert.AreEqual(284d, list.Bounds.Height, 1d);
        RenderLayout(window);
        session.Click(arrow);
        Assert.IsFalse(expander.IsExpanded);
        RenderLayout(window);
        session.Click(grip);
        RenderLayout(window);
        Assert.AreEqual(284d, list.Bounds.Height, 1d);

        Drag(window, grip, -CenterInWindow(grip, window).Y + 5);
        double expandedHeight = list.Bounds.Height;
        window.Height = 720;
        RenderLayout(window);
        Assert.IsLessThan(expandedHeight, list.Bounds.Height);
        var chat = window.GetVisualDescendants().OfType<ChatView>().Single();
        var input = chat.FindControl<TextBox>("MessageInputTextBox")!;
        Point inputBottom = input.TranslatePoint(new Point(0, input.Bounds.Height), window)!.Value;
        Assert.IsLessThanOrEqualTo(window.ClientSize.Height, inputBottom.Y);
        session.Click(input);
        window.KeyTextInput("Composer stays usable");
        Assert.AreEqual("Composer stays usable", input.Text);
    }

    private static void RenderLayout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
    }

    private static Point CenterInWindow(Control control, Window window)
        => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Drag(Window window, Control control, double deltaY)
    {
        Point start = CenterInWindow(control, window);
        Point end = start + new Vector(0, deltaY);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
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
