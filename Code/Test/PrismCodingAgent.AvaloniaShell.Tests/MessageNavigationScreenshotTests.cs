using AgentLib.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.ViewModels;
using ChatView = PrismCodingAgent.CodingShell.Views.ChatView;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class MessageNavigationScreenshotTests
{
    private const string Configuration = """{"PrimaryModel":"Offline","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline","ModelDefinitions":[{"ModelName":"Offline","ModelId":"offline","Provider":"openai"}]}]}""";

    public TestContext TestContext { get; set; } = null!;

    /// <summary>点击顶部被裁剪的消息时保持阅读位置，避免鼠标轻微移动选中多行。</summary>
    [TestMethod]
    public async Task ClickingPartiallyVisibleMessageShouldKeepScrollOffsetAndCaretAsync()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, Configuration);
        var window = session.Window;
        var chat = window.GetVisualDescendants().OfType<ChatView>().Single();
        var viewer = chat.FindControl<ScrollViewer>("MessagesScrollViewer")!;
        var messages = session.Model.ChatViewModel.Messages;
        var text = string.Join("\n", Enumerable.Range(1, 18).Select(i => $"Line {i} sample text for selection"));
        messages.Add(new MessageItemViewModel(new CopilotChatMessage(ChatRole.Assistant, text)));
        messages.Add(new MessageItemViewModel(new CopilotChatMessage(ChatRole.User, string.Join("\n", Enumerable.Repeat("More text", 120)))));
        chat.DataContext = null;
        chat.DataContext = session.Model.ChatViewModel;
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        chat.FindControl<TextBox>("MessageInputTextBox")!.Focus();
        var box = viewer.GetVisualDescendants().OfType<TextBox>().Single(item => item.Text == text);
        viewer.Offset += new Vector(0, box.TranslatePoint(default, viewer)!.Value.Y + 105);
        window.UpdateLayout();
        var offset = viewer.Offset;
        var point = box.TranslatePoint(new Point(100, 160), window)!.Value;

        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(point + new Vector(1, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(point, MouseButton.Left);
        window.UpdateLayout();

        Assert.IsTrue(box.IsFocused);
        Assert.AreEqual(offset, viewer.Offset);
        Assert.AreEqual(box.SelectionStart, box.SelectionEnd);
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Assert.AreEqual(1, Math.Abs(box.SelectionEnd - box.SelectionStart));
    }

    /// <summary>在真实聊天布局中验证上下跳转及消息顶部对齐。</summary>
    [TestMethod]
    public async Task ButtonsJumpBetweenMessageStartsAsync()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, Configuration);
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

    /// <summary>小箭头只停在消息开头和顶层文本与工具的切换处。</summary>
    [TestMethod]
    public async Task SectionButtonsSkipConsecutiveToolsAndExpandedDetailsAsync()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, Configuration);
        var chat = session.Window.GetVisualDescendants().OfType<ChatView>().Single();
        var viewer = chat.FindControl<ScrollViewer>("MessagesScrollViewer")!;
        var items = chat.FindControl<ItemsControl>("MessagesItemsControl")!;
        var previous = chat.FindControl<Button>("PreviousSectionButton")!;
        var next = chat.FindControl<Button>("NextSectionButton")!;
        var answer = new CopilotChatMessage(ChatRole.Assistant, Lines("检查计划"));
        answer.MessageItems.Add(new CopilotChatToolItem("search", "Search", "模块"));
        answer.MessageItems.Add(new CopilotChatToolItem("read", "ReadFile", "检查记录.txt")
        {
            Details = new CopilotChatMessage(ChatRole.Assistant, Lines("检查记录", 120))
        });
        answer.MessageItems.Add(new CopilotChatToolItem("verify", "Verify", "检查结果"));
        answer.MessageItems.Add(new CopilotChatTextItem(Lines("检查结论")));
        var messages = session.Model.ChatViewModel.Messages;
        messages.Clear();
        messages.Add(new MessageItemViewModel(new CopilotChatMessage(ChatRole.User, Lines("待检查模块"))));
        messages.Add(new MessageItemViewModel(answer));
        messages.Add(new MessageItemViewModel(new CopilotChatMessage(ChatRole.User, Lines("补充问题"))));
        chat.DataContext = null;
        chat.DataContext = session.Model.ChatViewModel;
        session.Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        var rows = items.ItemsPanelRoot!.Children;
        var parts = rows[1].GetVisualDescendants().OfType<ItemsControl>()
            .Single(control => control.Name == "MessagePartsList").ItemsPanelRoot!.Children;
        parts[2].GetVisualDescendants().OfType<Expander>().Single().IsExpanded = true;
        session.Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        viewer.ScrollToHome();
        session.Window.UpdateLayout();
        Assert.IsGreaterThan(viewer.Viewport.Height, parts[2].Bounds.Height);
        Assert.AreEqual(chat.FindControl<Button>("PreviousMessageButton")!.Bounds.Width, previous.Bounds.Width);
        Assert.AreEqual(chat.FindControl<Button>("NextMessageButton")!.Bounds.Width, next.Bounds.Width);
        Assert.AreEqual(24d, previous.Bounds.Height);
        Assert.AreEqual(24d, next.Bounds.Height);

        Jump(next, rows[1], "section-next-answer");
        Jump(next, parts[1], "section-next-tools");
        Jump(next, parts[4], "section-next-text");
        Jump(next, rows[2], "section-next-question");
        Jump(previous, parts[4], "section-previous-text");
        Jump(previous, parts[1], "section-previous-tools");
        Jump(previous, rows[1], "section-previous-answer");
        session.Click(previous);
        Assert.AreEqual(0d, viewer.Offset.Y, 1);

        void Jump(Button button, Control target, string screenshot)
        {
            session.Click(button);
            session.Capture(screenshot);
            double top = target.TranslatePoint(default, items.ItemsPanelRoot!)!.Value.Y;
            Assert.AreEqual(viewer.Viewport.Height / 3, top - viewer.Offset.Y, 1, screenshot);
        }

        static string Lines(string label, int count = 48) =>
            string.Join("\n", Enumerable.Range(1, count).Select(i => $"{label}：第 {i} 项"));
    }
}
