using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class CodingAgentGitDiffTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(new[] { "git", "diff" }, "-original line\n+updated line from working tree")]
    [DataRow(new[] { "git", "status", "--short" }, "AM sample.txt")]
    public async Task RunAsyncWhenModelQueriesSubrepositoryReturnsGitOutputAsync(string[] argv, string expectedOutput)
    {
        var cancellationToken = TestContext.CancellationToken;
        string workspace = Directory.CreateTempSubdirectory("coding-git-").FullName;
        TestContext.WriteLine(workspace);
        const string repositoryName = "sample repo";
        string repository = Directory.CreateDirectory(Path.Join(workspace, repositoryName)).FullName;
        var session = new CopilotChatSession(new FileSessionStorage(Path.Join(workspace, "session")));
        string file = Path.Join(repository, "sample.txt");
        await RunGitSetupAsync("init", "--quiet");
        await File.WriteAllTextAsync(file, "original line\n", cancellationToken);
        await RunGitSetupAsync("add", "--", "sample.txt");
        await File.WriteAllTextAsync(file, "updated line from working tree\n", cancellationToken);

        string? modelToolOutput = null;
        IChatClient client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (messages, options, _) => RespondAsync(messages, options),
        };
        var context = new CodingRunContext(new CodingToolContext { Session = session }, client,
            CopilotChatMessage.CreateAssistant(string.Empty, isPresetInfo: false));
        await using var agent = new CodingAgent();

        var run = await agent.RunAsync(context, "Show the unstaged changes in sample repo.", workspace,
            enableAutomaticCompression: false, cancellationToken: cancellationToken);
        await run.CompletionTask;

        TestContext.WriteLine(modelToolOutput ?? "No tool result received by the model.");
        StringAssert.Contains(modelToolOutput?.ReplaceLineEndings("\n"), expectedOutput);

        async Task RunGitSetupAsync(params string[] arguments)
        {
            var startInfo = CommandProcess.CreateStartInfo("git", repository);
            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            string output = await CommandProcess.RunAsync(startInfo, $"git {arguments[0]}", session.Logger, cancellationToken);
            StringAssert.Contains(output, "退出码: 0", output);
        }

        async IAsyncEnumerable<ChatResponseUpdate> RespondAsync(IEnumerable<ChatMessage> messages, ChatOptions? options)
        {
            await Task.CompletedTask;
            const string callId = "git-query";
            var result = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>()
                .SingleOrDefault(content => content.CallId == callId);
            if (result is not null)
            {
                modelToolOutput = result.Result?.ToString();
                yield return new ChatResponseUpdate(ChatRole.Assistant, "Git output received.");
                yield break;
            }

            var tool = options?.Tools?.OfType<AIFunction>().SingleOrDefault(function => function.Name == "ExecuteCommand");
            Assert.IsNotNull(tool);
            yield return new ChatResponseUpdate(ChatRole.Assistant,
            [
                new FunctionCallContent(callId, tool.Name, new Dictionary<string, object?>
                {
                    ["argv"] = argv,
                    ["workingDirectory"] = repositoryName,
                }),
            ]);
        }
    }
}
