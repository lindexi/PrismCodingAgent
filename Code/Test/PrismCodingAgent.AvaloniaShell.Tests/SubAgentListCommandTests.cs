using System.Text.Json;
using AgentLib.Coding;
using AgentLib.Coding.Tools;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class SubAgentListCommandTests
{
    [TestMethod]
    public async Task ListShowsOnlyConfiguredTasksWithoutExposingPromptsOrRestoringArchives()
    {
        await using var app = await WorkTaskTestHost.OpenAsync("current", "unconfigured", "archived");
        var current = app.WorkTasks[0];
        var archived = app.WorkTasks[2];
        await current.SaveAgentAsync(new() { Name = "reviewer", Description = "Review code", SystemPrompt = "private" });
        await archived.SaveAgentAsync(new() { SystemPrompt = "private" });
        await archived.ArchiveAsync();

        using var client = new FakeChatClient();
        AIFunction? command = null;
        client.OnGetStreamingResponseAsync = (_, options, _) =>
        {
            command = options?.Tools?.OfType<AIFunction>().Single(tool => tool.Name == "ExecuteCommand");
            return AsyncEnumerable.Repeat(new ChatResponseUpdate(ChatRole.Assistant, "OK"), 1);
        };
        var runtime = current.RequireRuntime();
        var tools = new CodingToolContext { Application = app, Session = runtime.ChatManager.SelectedSession };
        var context = new CodingRunContext(tools, client, CopilotChatMessage.CreateAssistant(string.Empty, false));
        var run = await runtime.CodingAgent.RunAsync(context, [new TextContent("list")]);
        await run.CompletionTask;
        Assert.IsNotNull(command);

        var output = await command.InvokeAsync(new AIFunctionArguments { ["argv"] = new[] { "subagent", "list" } });

        using var result = JsonDocument.Parse(Assert.IsInstanceOfType<string>(output));
        var tasks = result.RootElement.GetProperty("WorkTaskAgents");
        Assert.AreEqual(2, tasks.GetArrayLength());
        Assert.AreEqual(current.Id, tasks[0].GetProperty("Id").GetGuid());
        Assert.AreEqual("current", tasks[0].GetProperty("DisplayName").GetString());
        Assert.AreEqual("reviewer", tasks[0].GetProperty("Name").GetString());
        Assert.AreEqual("Review code", tasks[0].GetProperty("Description").GetString());
        Assert.AreEqual(archived.Id, tasks[1].GetProperty("Id").GetGuid());
        Assert.DoesNotContain("private", result.RootElement.GetRawText());
        Assert.IsNull(archived.Runtime);
    }
}
