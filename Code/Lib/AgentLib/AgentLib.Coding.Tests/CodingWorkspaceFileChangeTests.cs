using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using AgentLib.Tools;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class CodingWorkspaceFileChangeTests
{
    [TestMethod]
    public async Task FileToolsRecordSuccessfulWritesAcrossTurnsAndDelegationAsync()
    {
        string root = Directory.CreateTempSubdirectory("coding-file-changes-").FullName;
        string workspace = Directory.CreateDirectory(Path.Join(root, "workspace")).FullName;
        const string file = "sample.txt";
        string path = Path.Join(workspace, file);
        var session = new CopilotChatSession(new FileSessionStorage(Path.Join(root, "session")));
        var parent = new Queue<ChatResponseUpdate>([
            Call("create", "WriteFileContent", new() { ["filePath"] = file, ["content"] = "before" }),
            Call("delegate", "InvokeCodingSubAgent", new() { ["name"] = "worker", ["prompt"] = "Edit the file" }),
            Done(),
            Call("read-again", "ReadFileLines", new() { ["filePath"] = file, ["startLine"] = 1, ["endLine"] = 1 }),
            Call("overwrite", "WriteFileContent", new() { ["filePath"] = file, ["content"] = "final" }),
            Done(),
        ]);
        var child = new Queue<ChatResponseUpdate>([
            Call("read-child", "ReadFileLines", new() { ["filePath"] = file, ["startLine"] = 1, ["endLine"] = 1 }),
            Call("edit", "MultiReplaceStringInFile", new()
            {
                ["explanation"] = "Edit the file",
                ["replacements"] = new[]
                {
                    new { filePath = file, oldString = "before", newString = "after", explanation = "Replace text" },
                    new { filePath = file, oldString = "missing", newString = "unused", explanation = "Try another replacement" },
                },
            }),
            Call("submit", "ReturnOutputToParent", new() { ["text"] = "Edited the file" }),
            Done(),
        ]);
        using IChatClient client = new FakeChatClient
        {
            OnGetStreamingResponseAsync = (_, options, _) => RespondAsync(
                options?.Tools?.Any(tool => tool.Name == "ReturnOutputToParent") == true ? child : parent),
        };
        var toolContext = new CodingToolContext
        {
            Session = session,
            WorkspacePath = workspace,
            Options = new CodingChatRunOptions { EnableAutomaticCompression = false },
        };
        await using var agent = new CodingAgent();

        await RunTurnAsync("Create the file and delegate an edit");
        var cache = await agent.GetWorkspaceCacheAsync(CreateContext(), CancellationToken.None);
        await RunTurnAsync("Overwrite the file");

        var changes = cache!.FileChanges!.GetSnapshot();
        CollectionAssert.AreEqual(new[]
        {
            (path, (string?)null, "before"),
            (path, (string?)"before", "after"),
            (path, (string?)"after", "final"),
        }, changes.Select(change => change switch
        {
            WorkspaceFileChangeRecorder.Created created => (created.FilePath, (string?)null, created.Content),
            WorkspaceFileChangeRecorder.Modified modified =>
                (modified.FilePath, (string?)modified.Changes.Single().OldText, modified.Changes.Single().NewText),
            _ => throw new AssertFailedException($"Unexpected change: {change}"),
        }).ToArray());

        CodingRunContext CreateContext() => new(toolContext, client,
            CopilotChatMessage.CreateAssistant(string.Empty, isPresetInfo: false));

        async Task RunTurnAsync(string prompt)
        {
            var run = await agent.RunAsync(CreateContext(), [new TextContent(prompt)]);
            await run.CompletionTask;
        }
    }

    private static ChatResponseUpdate Call(string id, string name, Dictionary<string, object?> arguments) =>
        new(ChatRole.Assistant, [new FunctionCallContent(id, name, arguments)]) { FinishReason = ChatFinishReason.ToolCalls };

    private static ChatResponseUpdate Done() => new(ChatRole.Assistant, "Done.");

    private static async IAsyncEnumerable<ChatResponseUpdate> RespondAsync(Queue<ChatResponseUpdate> steps)
    {
        await Task.CompletedTask;
        yield return steps.Dequeue();
    }
}
