using AgentLib.Model;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.ViewModels;
using ChatView = PrismCodingAgent.CodingShell.Views.ChatView;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class MessageNavigationScreenshotTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>在真实聊天布局中验证上下跳转及消息顶部对齐。</summary>
    [TestMethod]
    public async Task ButtonsJumpBetweenMessageStartsAsync()
    {
        const string configuration = """{"PrimaryModel":"Offline","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline","ModelDefinitions":[{"ModelName":"Offline","ModelId":"offline","Provider":"openai"}]}]}""";
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, configuration);
        var chat = session.Window.GetVisualDescendants().OfType<ChatView>().Single();
        var viewer = chat.FindControl<ScrollViewer>("MessagesScrollViewer")!;
        var items = chat.FindControl<ItemsControl>("MessagesItemsControl")!;
        var previous = chat.FindControl<Button>("PreviousMessageButton")!;
        var next = chat.FindControl<Button>("NextMessageButton")!;
        for (int i = 1; i <= 8; i++)
        {
            session.Model.ChatViewModel.Messages.Add(new MessageItemViewModel(new CopilotChatMessage(ChatRole.User, $"请说明第 {i} 个模块的验证范围。")));
            session.Model.ChatViewModel.Messages.Add(new MessageItemViewModel(new CopilotChatMessage(ChatRole.Assistant, $"模块 {i} 的验证范围包括输入检查、正常流程和异常处理。\n建议先运行单元测试，再检查界面交互。")));
        }
        chat.DataContext = null;
        chat.DataContext = session.Model.ChatViewModel;
        session.Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        viewer.ScrollToHome();
        session.Window.UpdateLayout();
        Assert.IsTrue(previous.IsEnabled);
        session.Click(previous);
        session.Capture("message-navigation-top");
        Assert.AreEqual(0d, viewer.Offset.Y);
        var scrollbar = viewer.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
            .Single(bar => bar.TemplatedParent == viewer && bar.Orientation == Avalonia.Layout.Orientation.Vertical);
        Assert.AreEqual(scrollbar.Bounds.Width, previous.Bounds.Width);
        Assert.AreEqual(scrollbar.Bounds.Width, next.Bounds.Width);
        double inset = viewer.Viewport.Height / 3;
        var messages = items.ItemsPanelRoot!.Children;
        var target = messages.First(message => message.Bounds.Y > inset + 4);
        session.Click(next);
        session.Capture("message-navigation-next");
        Assert.AreEqual(inset, target.Bounds.Y - viewer.Offset.Y, 1);
        session.Click(next);
        viewer.Offset += new Avalonia.Vector(0, 3);
        session.Click(previous);
        session.Capture("message-navigation-previous");
        Assert.AreEqual(inset, target.Bounds.Y - viewer.Offset.Y, 1);
        session.Click(previous);
        Assert.AreEqual(0d, viewer.Offset.Y, 1);
    }
}
