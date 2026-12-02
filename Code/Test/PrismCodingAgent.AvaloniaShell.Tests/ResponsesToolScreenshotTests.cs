using System.Net;
using System.Text;
using System.Text.Json;
using AgentLib;
using AgentLib.Coding;
using AgentLib.Coding.Responses;
using AgentLib.Coding.Tools;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using AgentLib.Logging;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class ResponsesToolScreenshotTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ResponsesShouldRenderRegisteredToolSummariesAsync()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "ShellScreenshots", TestContext.TestName!,
            Lang.Current.IetfLanguageTag, Guid.NewGuid().ToString("N"));
        string workspace = Path.Combine(directory, "workspace");
        string source = Path.Combine(workspace, "sample-src");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "Example.cs"), "// Sample marker\nclass Example { }\n");
        using var http = new HttpClient(new ToolResponseHandler());
        var manager = new CopilotChatManager(new FileCopilotChatLogger(Path.Combine(directory, "logs")),
            new FileCopilotChatSessionStore(Path.Combine(directory, "sessions")));
        manager.AgentApiEndpointManager.HttpClient?.Dispose();
        manager.AgentApiEndpointManager.HttpClient = http;
        manager.AgentApiEndpointManager.LoadConfiguration(AgentApiManagerConfiguration.FromJsonString("""
            {"PrimaryModel":"demo","OpenAIConfigurationList":[{"EndPoint":"https://example.invalid/v1","Key":"offline-test-key",
            "ModelDefinitions":[{"ModelName":"demo","ModelId":"model-id","Provider":"test"}]}]}
            """));
        await using var runtime = new CodingAgent();
        var agent = new ResponsesCodingAgent(runtime);
        var context = await manager.CreateManualSendMessageContextAsync();
        var run = await agent.RunAsync(context, new CodingToolContext
        {
            Session = context.Session,
            WorkspacePath = workspace,
            Options = new CodingChatRunOptions { EnableAutomaticCompression = false },
        }, [new TextContent("Preview the tool calls.")]);
        await run.CompletionTask;

        using var projection = new MessageItemViewModel(context.AssistantChatMessage);
        var view = new ChatView();
        var items = new ItemsControl
        {
            ItemsSource = new[] { projection },
            ItemTemplate = view.FindControl<ItemsControl>("MessagesItemsControl")!.ItemTemplate,
            Margin = new Thickness(24),
        };
        view.Content = items;
        var window = new Window { Width = 960, Height = 620, Content = view, Background = Brushes.White };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            string path = Path.Combine(directory, "01-native-responses-tool-summaries.png");
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No rendered frame.");
            frame.Save(path, PngBitmapEncoderOptions.Default);
            TestContext.WriteLine(path);
            TestContext.AddResultFile(path);

            var headers = items.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.IsEffectivelyVisible && block.DataContext is CopilotChatToolItem)
                .GroupBy(block => (CopilotChatToolItem)block.DataContext!)
                .Select(group => string.Join(" | ", group.Select(block => block.Text)))
                .ToArray();
            CollectionAssert.AreEqual(new[]
            {
                "ListDirectory | sample-src",
                "ReadFileLines | sample-src\\Example.cs | 第 1–2 行",
                "WriteFileContent | generated\\Example.cs",
                "FindEntriesByName | “Example” | sample-src",
                "FindFilesMatchingPattern | “^// Sample” | sample-src · 正则",
                "MultiReplaceStringInFile | sample-src\\Example.cs | 1 项修改",
                "code_search | 2 个查询",
                "read_last_log_lines | 第 1–3 行",
                "ExecuteCommand | help one two three four \u2026",
            }, headers);
            var writeTitle = items.GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.IsEffectivelyVisible && block.Text == "WriteFileContent");
            Assert.AreEqual(FontWeight.SemiBold, writeTitle.FontWeight);
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class ToolResponseHandler : HttpMessageHandler
    {
        private int _requestCount;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int number = ++_requestCount;
            object[] output = number switch
            {
                1 =>
                [
                    Call("list", "ListDirectory", """{"directoryPath":"sample-src"}"""),
                    Call("read", "ReadFileLines", """{"filePath":"sample-src/Example.cs","startLine":1,"endLine":2}"""),
                    Call("write", "WriteFileContent", """{"filePath":"sample-src/generated/Example.cs","content":"// Generated example"}"""),
                    Call("find", "FindEntriesByName", """{"query":"Example","directoryPath":"sample-src"}"""),
                    Call("regex", "FindFilesMatchingPattern", """{"query":"^// Sample","directoryPath":"sample-src","useRegex":true}"""),
                    Call("replace", "MultiReplaceStringInFile", """{"replacements":[{"filePath":"sample-src/Example.cs","oldString":"Sample marker","newString":"Updated marker"}],"explanation":"Update sample comment"}"""),
                    Call("symbols", "code_search", """{"searchQueries":["Example","Sample"]}"""),
                    Call("logs", "read_last_log_lines", """{"startLine":1,"endLine":3}"""),
                    Call("command", "ExecuteCommand", """{"argv":["help","one","two","three","four","hidden"]}"""),
                ],
                2 =>
                [
                    new { type = "message", id = "msg_done", role = "assistant", status = "completed",
                        content = new[] { new { type = "output_text", text = "Done.", annotations = Array.Empty<object>() } } },
                ],
                _ => throw new InvalidOperationException("Unexpected Responses request."),
            };
            var events = output.Select((item, index) => new
            {
                type = "response.output_item.done", sequence_number = index + 1, output_index = index, item,
            }).Select(item => $"data: {JsonSerializer.Serialize(item)}\n\n");
            var completed = new
            {
                type = "response.completed", sequence_number = output.Length + 1,
                response = new { id = $"resp_{number}", status = "completed", output },
            };
            var created = new
            {
                type = "response.created", sequence_number = 0,
                response = new { id = $"resp_{number}", status = "in_progress", output = Array.Empty<object>() },
            };
            string stream = $"data: {JsonSerializer.Serialize(created)}\n\n"
                + string.Concat(events) + $"data: {JsonSerializer.Serialize(completed)}\n\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(stream, Encoding.UTF8, "text/event-stream"),
            });
        }

        private static object Call(string id, string name, string arguments) =>
            new { type = "function_call", id = $"fc_{id}", call_id = $"call_{id}", name, arguments, status = "completed" };
    }
}