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
    public async Task WorkTaskAgentListShowsOnlyNamesAndDescriptionsInDirectoryOrder()
    {
        await using var app = await WorkTaskTestHost.OpenAsync("current", "unconfigured", "unnamed", "archived");
        var archived = app.WorkTasks[3];
        await app.WorkTasks[0].SaveAgentAsync(new() { Name = "reviewer", Description = "Review code\nCheck tests", SystemPrompt = "private" });
        await app.WorkTasks[2].SaveAgentAsync(new() { Name = "  ", SystemPrompt = "private" });
        await archived.SaveAgentAsync(new() { Name = "writer" });
        await archived.ArchiveAsync();

        var output = await ExecuteAsync(app, "worktask", "agent", "list");

        Assert.AreEqual($"### reviewer{Environment.NewLine}{Environment.NewLine}Review code\nCheck tests{Environment.NewLine}{Environment.NewLine}### unnamed", output);
        Assert.IsNull(archived.Runtime);
    }

    [TestMethod]
    public async Task WorkTaskAgentListReportsNoAgentsWithPrompts()
    {
        await using var app = await WorkTaskTestHost.OpenAsync("current");
        await app.WorkTasks[0].SaveAgentAsync(new() { Name = "reviewer", SystemPrompt = "  " });

        Assert.AreEqual("当前没有已配置的工作任务智能体。", await ExecuteAsync(app, "worktask", "agent", "list"));
    }

    [TestMethod]
    public async Task SubAgentListDoesNotIncludeWorkTaskAgents()
    {
        await using var app = await WorkTaskTestHost.OpenAsync("current");
        await app.WorkTasks[0].SaveAgentAsync(new() { Name = "reviewer" });

        Assert.AreEqual("[]", await ExecuteAsync(app, "subagent", "list"));
    }

    private const string Message = "Review this:\r\n  line one\n-- line two";

    [TestMethod]
    [DataRow("code writer", $"""
        工作任务智能体「code writer」发来消息：

        {Message} end

        ---

        如需回信，请使用 `ExecuteCommand` 的 `worktask agent send "code writer" -- 消息正文` 向对方回信，直接回答不会送达对方
        """)]
    [DataRow(null, Message + " end")]
    public async Task SendIdentifiesSenderAndPreservesMultilineTextWithoutWaitingForReply(string? senderName, string expected)
    {
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, _, _) => ReplyAsync(messages.Last(m => m.Role == ChatRole.User).Text),
        };
        await using var app = await WorkTaskTestHost.OpenAsync("sender", "target");
        await app.WorkTasks[0].SaveAgentAsync(new() { Name = senderName });
        var target = app.WorkTasks[1];
        await target.SaveAgentAsync(new() { Name = "code reviewer" });
        var endpoints = target.RequireRuntime().EndpointManager;
        endpoints.RegisterLanguageModelProvider(new FakeLanguageModelProvider(client));
        endpoints.PrimaryModel = endpoints.GetSupportedModels().Single();
        try
        {
            var result = await ExecuteAsync(app, "worktask", "agent", "send", "code reviewer", "--", Message, "end")
                .WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual("已提交发往「code reviewer」的消息，不等待回复。", result);
            Assert.AreEqual(expected, await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally { release.TrySetResult(); }

        async IAsyncEnumerable<ChatResponseUpdate> ReplyAsync(string text)
        {
            received.TrySetResult(text);
            await release.Task;
            yield return new ChatResponseUpdate(ChatRole.Assistant, "done");
        }
    }

    [TestMethod]
    public async Task SendRejectsAmbiguousAgentNames()
    {
        await using var app = await WorkTaskTestHost.OpenAsync("first", "second");
        foreach (var task in app.WorkTasks) await task.SaveAgentAsync(new() { Name = "reviewer" });

        var output = await ExecuteAsync(app, "worktask", "agent", "send", "reviewer", "--", "review");

        Assert.AreEqual("存在多个名为「reviewer」的工作任务智能体，无法确定接收方。", output);
    }

    private static async Task<string> ExecuteAsync(CodingAgentApplication app, params string[] argv)
    {
        using var client = new FakeChatClient();
        AIFunction? command = null;
        client.OnGetStreamingResponseAsync = (_, options, _) =>
        {
            command = options?.Tools?.OfType<AIFunction>().Single(tool => tool.Name == "ExecuteCommand");
            return AsyncEnumerable.Repeat(new ChatResponseUpdate(ChatRole.Assistant, "OK"), 1);
        };
        var runtime = app.WorkTasks[0].RequireRuntime();
        var tools = new CodingToolContext { Application = app, Session = runtime.ChatManager.SelectedSession };
        var context = new CodingRunContext(tools, client, CopilotChatMessage.CreateAssistant(string.Empty, false));
        var run = await runtime.CodingAgent.RunAsync(context, [new TextContent("list")]);
        await run.CompletionTask;
        Assert.IsNotNull(command);
        var output = await command.InvokeAsync(new AIFunctionArguments { ["argv"] = argv });
        return Assert.IsInstanceOfType<string>(output);
    }
}
