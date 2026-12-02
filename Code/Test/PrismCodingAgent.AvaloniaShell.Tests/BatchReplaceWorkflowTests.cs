using System.Runtime.CompilerServices;
using System.Text.Json;
using AgentLib.Core.AgentApiManagers.Contexts;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class BatchReplaceWorkflowTests
{
    private const string ToolName = "MultiReplaceStringInFile";
    private const string Note = "Update the sample files";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task BatchReplaceShowsDiffInLiveAndReopenedSessionAsync()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "ShellScreenshots", TestContext.TestName!,
            Lang.Current.IetfLanguageTag, Guid.NewGuid().ToString("N"));
        var paths = CodingChatRoomPaths.Create(Path.Combine(directory, "app"));
        string workspace = Path.Combine(directory, "workspace");
        Directory.CreateDirectory(workspace);
        string firstFile = Path.Combine(workspace, "a.cs");
        string secondFile = Path.Combine(workspace, "b.cs");
        await File.WriteAllTextAsync(firstFile, "old");
        await File.WriteAllTextAsync(secondFile, "before");

        using var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, ct) => RespondAsync(messages, ct),
            OnGetResponseAsync = (_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Batch replace"))),
        };
        await using var shell = await ShellStartup.InitializeAsync(paths, new AvaloniaMainThreadDispatcher());
        var runtime = shell.ActiveWorkTask.Runtime ?? throw new InvalidOperationException("Missing chat runtime.");
        var manager = runtime.ChatManager;
        var model = new FakeLanguageModel(client)
        {
            ModelDefinition = new ModelDefinition { Provider = "test", ModelId = "test", ModelName = "Test" },
        };
        runtime.EndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider([model]));
        runtime.EndpointManager.PrimaryModel = model;
        var chat = shell.ChatViewModel;
        chat.RefreshAvailableModels();
        chat.RunOptions.EnableAutomaticCompression = false;
        chat.WorkspaceInput = workspace;
        await ((SimpleAsyncCommand)chat.ApplyWorkspaceCommand).ExecuteAsync();

        var window = new MainWindow { DataContext = shell, Width = 1150, Height = 800 };
        window.Show();
        try
        {
            string previous = Path.Join(workspace, "previous.cs");
            ((AgentLib.Tools.IWorkspaceFileChangeRecorder)runtime.CodingAgent.FileChangeRecorder).RecordCreated(previous, "previous session");
            await runtime.Controller.CreateNewSessionAsync();
            chat.InputText = "Update the sample files.";
            await ((SimpleAsyncCommand)chat.SendCommand).ExecuteAsync();
            Assert.IsTrue(chat.ChangedFiles!.Any(change => change.FilePath == previous));
            Guid sessionId = manager.SelectedSession.SessionId;
            var live = FindTool(manager.SelectedSession);
            Assert.AreEqual("new", await File.ReadAllTextAsync(firstFile), live.OutputText);
            Assert.AreEqual(string.Empty, await File.ReadAllTextAsync(secondFile));
            var liveText = CaptureDetails(window, live, directory, "live");

            await runtime.Controller.CreateNewSessionAsync();
            await runtime.Controller.OpenSessionAsync(sessionId);
            var reopened = FindTool(manager.SelectedSession);
            Assert.AreEqual(live.InputText.ReplaceLineEndings("\n"), reopened.InputText.ReplaceLineEndings("\n"));
            Assert.AreEqual(live.OutputText.ReplaceLineEndings("\n"), reopened.OutputText.ReplaceLineEndings("\n"));
            var reopenedText = CaptureDetails(window, reopened, directory, "reopened");

            var expected = new[] { Note, "a.cs", "−", "old", "+", "new", "b.cs", "−", "before", Lang.Current.ToolOutputText, live.OutputText };
            CollectionAssert.AreEqual(expected, liveText, $"Live input: {live.InputText}; screenshots: {directory}");
            expected[^1] = reopened.OutputText;
            CollectionAssert.AreEqual(expected, reopenedText, $"Reopened input: {reopened.InputText}; screenshots: {directory}");
        }
        finally
        {
            window.Close();
            window.FindControl<Button>("ConfirmExitButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    private static CopilotChatToolItem FindTool(CopilotChatSession session) => session.ChatMessages
        .SelectMany(message => message.MessageItems).OfType<CopilotChatToolItem>().Single(tool => tool.ToolName == ToolName);

    private string?[] CaptureDetails(MainWindow window, CopilotChatToolItem tool, string directory, string state)
    {
        window.UpdateLayout();
        var expander = window.GetVisualDescendants().OfType<DeferredExpander>().Single(item => ReferenceEquals(item.DataContext, tool));
        Assert.IsFalse(expander.IsExpanded);
        var title = expander.GetVisualDescendants().OfType<TextBlock>()
            .Single(block => block.IsEffectivelyVisible && block.Text == tool.ToolName);
        Assert.AreEqual(FontWeight.SemiBold, title.FontWeight);
        expander.IsExpanded = true;
        window.UpdateLayout();
        var visible = ((Visual)expander.Content!).GetVisualDescendants().Where(control => control.IsEffectivelyVisible).ToArray();
        var replacement = visible.OfType<TextBox>().Single(box => box.Text == "new");
        Assert.IsTrue(visible.OfType<TextBox>().All(box => box.IsReadOnly));
        Point start = replacement.TranslatePoint(new Point(1, replacement.Bounds.Height / 2), window)!.Value;
        Point end = start.WithX(start.X + 40);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Assert.AreEqual("new", replacement.SelectedText);
        var textBorder = replacement.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PART_BorderElement");
        Assert.AreEqual(Colors.Transparent, ((ISolidColorBrush)textBorder.Background!).Color);

        var viewport = expander.FindAncestorOfType<ScrollContentPresenter>()!;
        var scrollViewer = viewport.FindAncestorOfType<ScrollViewer>()!;
        Point titlePosition = title.TranslatePoint(default, viewport)!.Value;
        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, Math.Max(0, scrollViewer.Offset.Y + titlePosition.Y - 8));
        window.UpdateLayout();
        Point visibleTitle = title.TranslatePoint(default, viewport)!.Value;
        Assert.IsTrue(visibleTitle.Y >= 0 && visibleTitle.Y + title.Bounds.Height <= viewport.Bounds.Height);

        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Missing rendered window.");
        string path = Path.Combine(directory, $"batch-replace-{state}.png");
        frame.Save(path, PngBitmapEncoderOptions.Default);
        TestContext.WriteLine(path);
        TestContext.AddResultFile(path);
        return visible.Where(control => control is TextBlock or TextBox)
            .Select(control => control is TextBox box ? box.Text : ((TextBlock)control).Text).ToArray();
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> RespondAsync(IEnumerable<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var results = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToArray();
        if (results.Length == 0)
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant,
                [ReadFile("a.cs"), ReadFile("b.cs")]);
            yield break;
        }
        if (results.Any(result => result.CallId == "batch-replace"))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, "Done.");
            yield break;
        }

        using var replacements = JsonDocument.Parse("""
            [{"filePath":"a.cs","oldString":"old","newString":"new"},{"filePath":"b.cs","oldString":"before","newString":""}]
            """);
        yield return new ChatResponseUpdate(ChatRole.Assistant,
            [new FunctionCallContent("batch-replace", ToolName, new Dictionary<string, object?>
            {
                ["explanation"] = Note,
                ["replacements"] = replacements.RootElement.Clone(),
            })]);
        await Task.CompletedTask;
    }

    private static FunctionCallContent ReadFile(string filePath) => new($"read-{filePath}", "ReadFileLines",
        new Dictionary<string, object?> { ["filePath"] = filePath, ["startLine"] = 1, ["endLine"] = 1 });
}
