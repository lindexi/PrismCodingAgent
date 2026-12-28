using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class WorkTaskSessionRestoreTests
{
    private readonly CodingChatRoomPaths _paths = CodingChatRoomPaths.Create(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
    private readonly AvaloniaMainThreadDispatcher _dispatcher = new();

    [TestMethod]
    public async Task RestartShouldShowFirstTasksSavedMessagesAsync()
    {
        await using (var shell = await ShellStartup.InitializeAsync(_paths, _dispatcher))
        {
            await using var application = shell.Application;
            await SaveMessageAsync(shell.ActiveWorkTask);
        }

        await using var restarted = await ShellStartup.InitializeAsync(_paths, _dispatcher);
        Assert.AreEqual("saved question", restarted.ChatViewModel.Messages.OfType<MessageItemViewModel>().Single(item => !item.Message.IsPresetInfo).Content);
    }

    [TestMethod]
    public async Task MissingSessionShouldLeaveEmptyChatAsync()
    {
        await using (var shell = await ShellStartup.InitializeAsync(_paths, _dispatcher))
        {
            Assert.IsTrue(shell.ChatViewModel.ShowWelcome);
        }

        await using var restarted = await ShellStartup.InitializeAsync(_paths, _dispatcher);
        Assert.IsTrue(restarted.ChatViewModel.ShowWelcome);
    }

    [TestMethod]
    public async Task InactiveTaskShouldKeepSessionUntilFirstActivationAcrossRestartsAsync()
    {
        Guid id = await PrepareInactiveTaskAsync();
        await using (var shell = await ShellStartup.InitializeAsync(_paths, _dispatcher))
        {
            Assert.IsTrue(shell.WorkTasks[1].Chat.ShowWelcome);
        }

        await using var restarted = await ShellStartup.InitializeAsync(_paths, _dispatcher);
        var activate = (SimpleAsyncCommand<WorkTaskItemViewModel>)restarted.ActivateWorkTaskCommand;
        await activate.ExecuteAsync(restarted.WorkTasks[1]);
        Assert.AreEqual(id, restarted.ChatViewModel.CurrentSessionId);
        var message = restarted.ChatViewModel.Messages.Last();
        await activate.ExecuteAsync(restarted.WorkTasks[0]);
        await activate.ExecuteAsync(restarted.WorkTasks[1]);
        Assert.AreSame(message, restarted.ChatViewModel.Messages.Last());
    }

    [TestMethod]
    public async Task McpShouldRestoreInactiveSessionWithoutSelectingTaskAsync()
    {
        Guid id = await PrepareInactiveTaskAsync();
        await using var shell = await ShellStartup.InitializeAsync(_paths, _dispatcher);
        var tools = new ShellMcpTools(shell.Application!, null);
        var result = await tools.GetWorkTaskMessagesAsync(shell.WorkTasks[1].Id, CancellationToken.None);
        Assert.AreEqual((id, shell.WorkTasks[0]), (result.SessionId, shell.ActiveWorkTask));
    }

    private async Task<Guid> PrepareInactiveTaskAsync()
    {
        await using var shell = await ShellStartup.InitializeAsync(_paths, _dispatcher);
        await using var application = shell.Application;
        var task = shell.ActiveWorkTask;
        await SaveMessageAsync(task);
        await shell.Application.CreateWorkTaskAsync();
        return task.Chat.CurrentSessionId;
    }

    private static async Task SaveMessageAsync(WorkTaskItemViewModel task)
    {
        var runtime = task.Runtime!;
        await runtime.ChatManager.AppendMessageAsync(new CopilotChatMessage(ChatRole.User, "saved question"));
        await runtime.Controller.SaveSessionAsync(runtime.ChatManager.SelectedSession);
    }
}
