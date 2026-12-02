using System.Text.Json;
using AgentLib.Tools;
using Microsoft.Extensions.AI;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class WorkspaceToolCancellationTests
{
    [TestMethod]
    [DataRow("ListDirectory", "{}")]
    [DataRow("FindEntriesByName", """{"query":"Sample"}""")]
    [DataRow("FindFilesMatchingPattern", """{"query":"Sample"}""")]
    [DataRow("ReadFileLines", """{"filePath":"sample.txt","startLine":1,"endLine":1}""")]
    [DataRow("WriteFileContent", """{"filePath":"sample.txt","content":"Sample"}""")]
    [DataRow("ReplaceStringInFile", """{"filePath":"sample.txt","oldString":"Sample","newString":"Updated"}""")]
    [DataRow("MultiReplaceStringInFile", """{"replacements":[],"explanation":"Sample"}""")]
    public async Task WorkspaceToolHonorsInvocationCancellationAsync(string toolName, string json)
    {
        var provider = new WorkspaceToolProvider();
        var tool = (AIFunction)provider.CreateDefaultToolRegistrations()
            .Single(registration => registration.Tool.Name == toolName).Tool;
        var arguments = JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!;
        Assert.IsFalse(tool.JsonSchema.GetProperty("properties").TryGetProperty("cancellationToken", out _));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await tool.InvokeAsync(new AIFunctionArguments(arguments), cancellation.Token));
    }
}