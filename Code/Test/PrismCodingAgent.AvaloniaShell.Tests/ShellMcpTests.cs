using System.Text.Json;
using Avalonia.Headless;
using DotNetCampus.ModelContextProtocol.Clients;
using DotNetCampus.ModelContextProtocol.Protocol.Messages;
using PrismCodingAgent.CodingShell.Infrastructure;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
[DoNotParallelize]
public sealed class ShellMcpTests
{
    [TestMethod]
    public async Task McpToolsManageTaskWithoutSelectingItAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var dispatcher = new AvaloniaMainThreadDispatcher();
        await using var shell = await ShellStartup.InitializeAsync(CodingChatRoomPaths.Create(root), dispatcher);
        Guid selectedId = shell.ActiveWorkTask.Id;
        var host = new ShellMcpHost(shell.Application!, null);
        try
        {
            McpConnectionInfo connection = await host.StartAsync(Path.GetFileName(root));
            await using var client = new McpClientBuilder("PrismCodingAgent.Tests", "1.0.0")
                .WithHttp(connection.HttpUrl).Build();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            CancellationToken ct = timeout.Token;
            JsonElement created = await CallStructuredAsync(client, "create_work_task", new { displayName = "MCP test" }, ct);
            Guid taskId = created.GetProperty("id").GetGuid();
            await client.CallToolAsync("set_work_task_workspace", JsonSerializer.SerializeToElement(new { taskId, path = root }), ct);
            await client.CallToolAsync("set_work_task_workspace", JsonSerializer.SerializeToElement(new { taskId, path = "" }), ct);
            var effort = await client.CallToolAsync("set_work_task_reasoning_effort",
                JsonSerializer.SerializeToElement(new { taskId, effort = "high" }), ct);
            Assert.AreNotEqual(true, effort.IsError, effort.ToString());
            JsonElement active = await CallStructuredAsync(client, "get_work_task", new { taskId }, ct);
            JsonElement messages = await CallStructuredAsync(client, "get_work_task_messages", new { taskId }, ct);
            await client.CallToolAsync("archive_work_task", JsonSerializer.SerializeToElement(new { taskId }), ct);
            await client.CallToolAsync("rename_work_task", JsonSerializer.SerializeToElement(new { taskId, displayName = "Renamed" }), ct);
            JsonElement archived = await CallStructuredAsync(client, "get_work_task", new { taskId }, ct);
            JsonElement restored = await CallStructuredAsync(client, "restore_work_task", new { taskId }, ct);
            await client.CallToolAsync("set_work_task_reasoning_effort", JsonSerializer.SerializeToElement(new { taskId, effort = "default" }), ct);
            JsonElement reset = await CallStructuredAsync(client, "get_work_task", new { taskId }, ct);
            await client.CallToolAsync("delete_work_task", JsonSerializer.SerializeToElement(new { taskId }), ct);
            CallToolResult deleted = await client.CallToolAsync("get_work_task", JsonSerializer.SerializeToElement(new { taskId }), ct);

            Assert.AreEqual((selectedId, true, "Renamed", taskId, true, true),
                (shell.ActiveWorkTask.Id, archived.GetProperty("isArchived").GetBoolean(),
                    restored.GetProperty("displayName").GetString(), restored.GetProperty("id").GetGuid(),
                    deleted.IsError == true, reset.GetProperty("reasoningEffort").ValueKind == JsonValueKind.Null));
            Assert.AreEqual((JsonValueKind.Null, "high", messages.GetProperty("sessionId").GetGuid()),
                (active.GetProperty("workspacePath").ValueKind, active.GetProperty("reasoningEffort").GetString(),
                    active.GetProperty("state").GetProperty("sessionId").GetGuid()));
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [TestMethod]
    [DataRow("HTTP")]
    [DataRow("IPC")]
    public async Task DesktopEndpointServesWorkTasksAsync(string transport)
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var dispatcher = new AvaloniaMainThreadDispatcher();
        await using var shell = await ShellStartup.InitializeAsync(CodingChatRoomPaths.Create(root), dispatcher);
        var host = new ShellMcpHost(shell.Application!, null);
        try
        {
            McpConnectionInfo connection = await host.StartAsync(Path.GetFileName(root));
            var builder = new McpClientBuilder("PrismCodingAgent.Tests", "1.0.0");
            await using var client = (transport == "HTTP"
                ? builder.WithHttp(connection.HttpUrl)
                : builder.WithDotNetCampusIpc(connection.IpcServiceName)).Build();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

            JsonElement result = await CallStructuredAsync(client, "list_work_tasks", null, timeout.Token);

            Assert.AreEqual(shell.ActiveWorkTask.Id, result.GetProperty("tasks")[0].GetProperty("id").GetGuid());
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [TestMethod]
    public async Task SecondHostShouldAppendItsHttpPortToIpcServiceNameAsync()
    {
        string name = Guid.NewGuid().ToString("N");
        var dispatcher = new AvaloniaMainThreadDispatcher();
        await using var shell = await ShellStartup.InitializeAsync(CodingChatRoomPaths.Create(Path.Combine(Path.GetTempPath(), name)), dispatcher);
        var first = new ShellMcpHost(shell.Application!, null);
        var second = new ShellMcpHost(shell.Application!, null);
        try
        {
            var primary = await first.StartAsync(name);
            var secondary = await second.StartAsync(name);

            int port = new Uri(primary.HttpUrl).Port;
            Assert.AreEqual(port == 25993 ? name : name + port, primary.IpcServiceName);
            Assert.AreEqual(name + new Uri(secondary.HttpUrl).Port, secondary.IpcServiceName);
        }
        finally
        {
            await Task.WhenAll(first.StopAsync(), second.StopAsync());
        }
    }

    [TestMethod]
    public async Task MissingImagePathShouldBeReportedByTheSendToolAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string imagePath = Path.Combine(root, "missing.png");
        var dispatcher = new AvaloniaMainThreadDispatcher();
        await using var shell = await ShellStartup.InitializeAsync(CodingChatRoomPaths.Create(root), dispatcher);
        var host = new ShellMcpHost(shell.Application!, null);
        try
        {
            McpConnectionInfo connection = await host.StartAsync(Path.GetFileName(root));
            await using var client = new McpClientBuilder("PrismCodingAgent.Tests", "1.0.0")
                .WithHttp(connection.HttpUrl).Build();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var arguments = JsonSerializer.SerializeToElement(new { taskId = shell.ActiveWorkTask.Id, imagePaths = new[] { imagePath } });

            CallToolResult result = await client.CallToolAsync("send_work_task_message", arguments, timeout.Token);

            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Content.OfType<TextContentBlock>().Single().Text, imagePath);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private static async Task<JsonElement> CallStructuredAsync(McpClient client, string toolName, object? arguments,
        CancellationToken cancellationToken)
    {
        CallToolResult result = await client.CallToolAsync(toolName,
            arguments is null ? null : JsonSerializer.SerializeToElement(arguments), cancellationToken);
        Assert.AreNotEqual(true, result.IsError, $"{toolName}: {result}");
        return result.StructuredContent ?? throw new AssertFailedException($"{toolName}: missing structured content.");
    }
}
