using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgentLib;
using AgentLib.Core.AgentApiManagers.Contexts;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.WpfShell.Tests;

[WpfTestClass]
public sealed class WpfBatchReplaceWorkflowTests
{
    private const string BatchTool = "MultiReplaceStringInFile";
    private const string SingleTool = "ReplaceStringInFile";
    private const string FilePath = "src/Views/a.cs";
    private const string Note = "Update the sample file";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(BatchTool)]
    [DataRow(SingleTool)]
    public async Task FileReplacementShowsStandardHeaderInLiveAndReopenedSessionAsync(string toolName) => await WpfTestClassAttribute.RunUiAsync(async () =>
    {
        string root = Path.Combine(Path.GetTempPath(), $"wpf-batch-replace-{Guid.NewGuid():N}");
        string workspace = Directory.CreateDirectory(Path.Combine(root, "workspace")).FullName;
        string file = Path.Combine(workspace, FilePath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "before");
        using var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, ct) => RespondAsync(messages, toolName, ct),
            OnGetResponseAsync = (_, _, _) => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, Note))),
        };
        var window = (MainWindow)await ((App)Application.Current).OpenAsync(["--data-directory", Path.Combine(root, "app")]);
        window.Closing += (_, args) => args.Cancel = false;
        await using var shell = (MainViewModel)window.DataContext;
        using var screenshots = new WpfScreenshotSession(window, TestContext);
        var chat = shell.ChatViewModel;
        const BindingFlags nonPublicInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        var manager = (CopilotChatManager)typeof(ChatViewModel).GetField("_chatManager", nonPublicInstance)!.GetValue(chat)!;
        var model = new FakeLanguageModel(client)
        {
            ModelDefinition = new ModelDefinition { Provider = "test", ModelId = "test", ModelName = "Test" },
        };
        manager.AgentApiEndpointManager.RegisterLanguageModelProvider(new FakeLanguageModelProvider([model]));
        manager.AgentApiEndpointManager.PrimaryModel = model;
        typeof(ChatViewModel).GetMethod("RefreshAvailableModels", nonPublicInstance)!.Invoke(chat, [null]);
        chat.RunOptions.EnableAutomaticCompression = false;
        chat.WorkspaceInput = workspace;
        chat.ApplyWorkspaceCommand.Execute(null);
        await WpfInput.WaitAsync(() => chat.NextRunWorkspacePath == workspace && !chat.IsChangingWorkspace, "Workspace was not applied.");
        chat.InputText = Note;
        Assert.IsTrue(chat.SendCommand.CanExecute(null));
        chat.SendCommand.Execute(null);
        await WpfInput.WaitAsync(() => !chat.IsRunning && FindTool(manager.SelectedSession, toolName) is { HasOutputText: true }, "Batch replacement did not finish.");

        Guid sessionId = manager.SelectedSession.SessionId;
        var live = FindTool(manager.SelectedSession, toolName)!;
        Assert.AreEqual("after", await File.ReadAllTextAsync(file), live.OutputText);
        await AssertPreviewAsync(screenshots, live, "batch-replace-live");

        shell.SessionListViewModel.CreateNewSessionCommand.Execute(null);
        await WpfInput.WaitAsync(() => chat.CurrentSessionId != sessionId, "New session did not open.");
        shell.OpenHistoryCommand.Execute(null);
        await WpfInput.WaitAsync(() => shell.SessionListViewModel.Sessions.Any(item => item.SessionId == sessionId && shell.OpenSessionCommand.CanExecute(item)), "Original session is not available in history.");
        shell.OpenSessionCommand.Execute(shell.SessionListViewModel.Sessions.Single(item => item.SessionId == sessionId));
        await WpfInput.WaitAsync(() => chat.CurrentSessionId == sessionId, "Original session did not reopen.");

        var reopened = FindTool(manager.SelectedSession, toolName)!;
        Assert.AreEqual(live.InputText.ReplaceLineEndings("\n"), reopened.InputText.ReplaceLineEndings("\n"));
        await AssertPreviewAsync(screenshots, reopened, "batch-replace-reopened");
    });

    private static CopilotChatToolItem? FindTool(CopilotChatSession session, string toolName) => session.ChatMessages
        .SelectMany(message => message.MessageItems).OfType<CopilotChatToolItem>().SingleOrDefault(tool => tool.ToolName == toolName);

    private static async Task AssertPreviewAsync(WpfScreenshotSession screenshots, CopilotChatToolItem tool, string name)
    {
        var window = screenshots.Window;
        await WpfInput.WaitAsync(() => Descendants(window).OfType<DeferredExpander>().Any(item => item.IsVisible && ReferenceEquals(item.Details, tool)), "Batch replacement card was not rendered.");
        var expander = Descendants(window).OfType<DeferredExpander>().Single(item => item.IsVisible && ReferenceEquals(item.Details, tool));
        Assert.IsFalse(expander.IsExpanded);
        var header = Descendants(expander).OfType<TextBlock>().Where(block => block.IsVisible).ToArray();
        Assert.AreEqual(FontWeights.SemiBold, header.Single(block => block.Text == tool.ToolName).FontWeight);
        Assert.IsTrue(header.Any(block => block.Text == @"Views\a.cs"));
        if (tool.ToolName != BatchTool)
        {
            await screenshots.CaptureAsync(name);
            return;
        }

        expander.IsExpanded = true;
        expander.BringIntoView();
        await screenshots.CaptureAsync(name);
        var text = Descendants((FrameworkElement)expander.Content).OfType<FrameworkElement>()
            .Where(element => element.IsVisible)
            .Select(element => element switch
            {
                TextBlock block => block.Text,
                TextBox box => box.Text,
                _ => null,
            })
            .Where(value => !string.IsNullOrEmpty(value)).ToArray();
        CollectionAssert.AreEqual(new[] { Note, FilePath, Note, "−", "before", "+", "after", Lang.Current.Chat.Tool.Output, tool.OutputText },
            text, $"Visible preview text: {string.Join(" | ", text)}");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> RespondAsync(IEnumerable<ChatMessage> messages, string toolName,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var results = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToArray();
        if (results.Length == 0)
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant,
                [new FunctionCallContent("read", "ReadFileLines", new Dictionary<string, object?>
                { ["filePath"] = FilePath, ["startLine"] = 1, ["endLine"] = 1 })]);
        }
        else if (results.Any(result => result.CallId == "replace"))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, "Done.");
        }
        else
        {
            var edit = new Dictionary<string, object?>
            {
                ["filePath"] = FilePath, ["oldString"] = "before", ["newString"] = "after", ["explanation"] = Note,
            };
            var arguments = toolName == BatchTool
                ? new Dictionary<string, object?> { ["explanation"] = Note, ["replacements"] = JsonSerializer.SerializeToElement(new[] { edit }) }
                : edit;
            yield return new ChatResponseUpdate(ChatRole.Assistant, [new FunctionCallContent("replace", toolName, arguments)]);
        }
        await Task.CompletedTask;
    }
}
