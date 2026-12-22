using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.WpfShell.Tests;

[WpfTestClass]
public sealed class WpfChatScrollTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task PublicProjectionFollowsPausesAndResumesThroughRealWheelAsync() => await WpfTestClassAttribute.RunUiAsync(async () =>
    {
        var resources = new MainWindow();
        resources.Show();
        resources.Close();
        await WpfInput.ClickAsync((Button)resources.FindName("ConfirmExitButton"));
        await WpfInput.WaitAsync(() => !resources.IsVisible, "Resource window did not close.");
        var viewer = (ScrollViewer)resources.FindName("MessagesScrollViewer");
        ((Panel)viewer.Parent).Children.Remove(viewer);
        viewer.AddHandler(FrameworkElement.RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler((_, e) =>
            TestContext.WriteLine($"BringIntoView source={e.OriginalSource.GetType().Name}; target={e.TargetObject.GetType().Name}; rect={e.TargetRect}; offset={viewer.VerticalOffset}; focus={System.Windows.Input.Keyboard.FocusedElement?.GetType().Name}")), true);
        viewer.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
            TestContext.WriteLine($"Scroll source={e.OriginalSource.GetType().Name}; outer={ReferenceEquals(e.OriginalSource, viewer)}; delta={e.VerticalChange}; extentDelta={e.ExtentHeightChange}; viewportDelta={e.ViewportHeightChange}; offset={viewer.VerticalOffset}; extent={viewer.ExtentHeight}")), true);
        var items = (ItemsControl)resources.FindName("HistoryMessages");
        var message = new CopilotChatMessage(ChatRole.Assistant, Lines(60));
        using var projection = new MessageItemViewModel(message);
        items.ItemsSource = new ObservableCollection<ChatEntryViewModel> { projection };
        var surface = new Grid { Background = Brushes.White };
        surface.Children.Add(viewer);
        var window = new Window { Width = 820, Height = 520, Content = surface };
        try
        {
            window.Show();
            using var screenshots = new WpfScreenshotSession(window, TestContext);
            await screenshots.CaptureAsync("initial-layout-diagnostic");
            TestContext.WriteLine($"Initial extent={viewer.ExtentHeight}; viewport={viewer.ViewportHeight}; offset={viewer.VerticalOffset}; items={items.Items.Count}; visible={viewer.IsVisible}; size={viewer.ActualWidth}x{viewer.ActualHeight}");
            await WpfInput.WaitAsync(() => viewer.ScrollableHeight > 300 && AtBottom(viewer), "Initial long message did not follow tail.");
            await screenshots.CaptureAsync("scroll-before-public-projection-tail");
            double initialExtent = viewer.ExtentHeight;
            message.AppendText(Lines(6));
            await WpfInput.WaitAsync(() => viewer.ExtentHeight > initialExtent && AtBottom(viewer), "Appended text did not follow tail.");
            for (int notch = 0; notch < 4; notch++)
            {
                double beforeWheel = viewer.VerticalOffset;
                await WpfInput.WheelAsync(viewer, 120);
                await WpfInput.WaitAsync(() => viewer.VerticalOffset < beforeWheel, "Real wheel did not scroll up.");
            }
            double pausedOffset = viewer.VerticalOffset;
            double pausedExtent = viewer.ExtentHeight;
            message.AppendText(Lines(6));
            await WpfInput.WaitAsync(() => viewer.ExtentHeight > pausedExtent, "Paused append did not reach layout.");
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(pausedOffset, viewer.VerticalOffset, 1, "Appending pulled the user away from older text.");
            await screenshots.CaptureAsync("scroll-user-up-append-keeps-position");
            while (!AtBottom(viewer))
            {
                double beforeWheel = viewer.VerticalOffset;
                await WpfInput.WheelAsync(viewer, -120);
                await WpfInput.WaitAsync(() => viewer.VerticalOffset > beforeWheel, "Real wheel did not return to tail.");
            }
            double resumedExtent = viewer.ExtentHeight;
            message.AppendText(Lines(6));
            await WpfInput.WaitAsync(() => viewer.ExtentHeight > resumedExtent && AtBottom(viewer), "Following did not resume.");
            var details = new CopilotChatMessage(ChatRole.Tool, Lines(18) + "END OF TOOL / 工具末尾");
            details.MessageItems.Add(new CopilotChatImageItem(WpfMessageImageTests.CreateImage(), "image/png"));
            message.MessageItems.Add(new CopilotChatToolItem("scroll-fixture", "Expand details / 展开详情", "Public projection, no execution / 公开投影非执行") { Details = details });
            await WpfInput.WaitAsync(() => Descendants(items).OfType<Expander>().Any(), "Tool header did not appear.");
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var expander = Descendants(items).OfType<Expander>().Single();
            await WpfInput.ClickAsync(Descendants(expander).OfType<ToggleButton>().First());
            await WpfInput.WaitAsync(() => expander.IsExpanded && AtBottom(viewer), "Expanded long tool did not remain reachable.");
            await screenshots.CaptureAsync("scroll-after-expanded-tool-tail");
            var image = Descendants(expander).OfType<BinaryImage>().Single();
            Rect bounds = image.TransformToAncestor(viewer).TransformBounds(new Rect(image.RenderSize));
            Assert.IsTrue(bounds.Top >= 0 && bounds.Bottom <= viewer.ActualHeight && bounds.Left >= 0 && bounds.Right <= viewer.ActualWidth, $"Expanded image is not reachable: {bounds}");
            Assert.IsTrue(Descendants(expander).OfType<TextBox>().Any(text => text.Text.Contains("END OF TOOL") && text.IsVisible));
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>验证消息跳转按钮与滚动条等宽，且跳转不改变视口高度。</summary>
    [TestMethod]
    public async Task ButtonsJumpBetweenMessagesAsync() => await WpfTestClassAttribute.RunUiAsync(async () =>
    {
        var resources = new MainWindow();
        resources.Show();
        resources.Close();
        await WpfInput.ClickAsync((Button)resources.FindName("ConfirmExitButton"));
        await WpfInput.WaitAsync(() => !resources.IsVisible, "Resource window did not close.");
        var viewer = (ScrollViewer)resources.FindName("MessagesScrollViewer");
        var items = (ItemsControl)resources.FindName("HistoryMessages");
        ((Panel)viewer.Parent).Children.Remove(viewer);
        var window = new Window { Width = 820, Height = 520, Content = viewer };
        using var first = new MessageItemViewModel(new CopilotChatMessage(ChatRole.User, Lines(12)));
        var reply = new CopilotChatMessage(ChatRole.Assistant, Lines(18));
        reply.MessageItems.Add(new CopilotChatToolItem("first", "展开长工具", "详情")
        {
            Details = new CopilotChatMessage(ChatRole.Tool, Lines(120))
        });
        reply.MessageItems.Add(new CopilotChatToolItem("second", "连续工具", "详情"));
        reply.AppendText(Lines(40));
        using var second = new MessageItemViewModel(reply);
        try
        {
            items.ItemsSource = new[] { first, second };
            window.Show();
            await WpfInput.WaitAsync(() => viewer.ScrollableHeight > 0 && AtBottom(viewer), "Messages did not load.");
            var previous = (Button)viewer.Template.FindName("PreviousMessageButton", viewer);
            var next = (Button)viewer.Template.FindName("NextMessageButton", viewer);
            var bar = (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar", viewer);
            var up = (Button)viewer.Template.FindName("PreviousSectionButton", viewer);
            var down = (Button)viewer.Template.FindName("NextSectionButton", viewer);
            double buttonTop = bar.TranslatePoint(new Point(), viewer).Y + bar.ActualHeight;
            foreach (var button in new[] { previous, up, down, next })
            {
                Assert.IsTrue(button.IsEnabled);
                Assert.AreEqual(16d, button.ActualWidth);
                Assert.AreEqual(24d, button.ActualHeight);
                Assert.AreEqual(buttonTop, button.TranslatePoint(new Point(), viewer).Y, 1);
                buttonTop += button.ActualHeight;
            }
            Assert.AreEqual(viewer.ActualHeight, viewer.ViewportHeight, 1);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            viewer.ScrollToTop();
            await WpfInput.WaitAsync(() => viewer.VerticalOffset == 0, "Could not reach the first message.");
            await WpfInput.ClickAsync(previous);
            Assert.AreEqual(0d, viewer.VerticalOffset);
            await WpfInput.ClickAsync(next);
            var container = (UIElement)items.ItemContainerGenerator.ContainerFromIndex(1);
            await WpfInput.WaitAsync(() => Math.Abs(container.TranslatePoint(new Point(), viewer).Y - viewer.ViewportHeight / 3) < 1, "Next message did not align.");
            using var screenshots = new WpfScreenshotSession(window, TestContext);
            await screenshots.CaptureAsync("message-navigation-next");
            var parts = Descendants(container).OfType<ItemsControl>().First(control => control.Name == "TopLevelItems");
            var tool = (UIElement)parts.ItemContainerGenerator.ContainerFromIndex(1);
            var text = (UIElement)parts.ItemContainerGenerator.ContainerFromIndex(3);
            async Task JumpAsync(Button button, UIElement target, string step)
            {
                await WpfInput.ClickAsync(button);
                await WpfInput.WaitAsync(() => Math.Abs(target.TranslatePoint(new Point(), viewer).Y - viewer.ViewportHeight / 3) < 1, step);
                await screenshots.CaptureAsync(step);
            }

            await JumpAsync(down, tool, "section-down-tools");
            await JumpAsync(down, text, "section-down-skip-consecutive-tools");
            await JumpAsync(up, tool, "section-up-tools");
            await WpfInput.ClickAsync(Descendants(tool).OfType<ToggleButton>().First());
            await WpfInput.WaitAsync(() => tool.RenderSize.Height > viewer.ViewportHeight * 2, "Long tool did not expand.");
            await screenshots.CaptureAsync("section-expanded-tool");
            await JumpAsync(down, text, "section-down-expanded-tool");
            await JumpAsync(up, tool, "section-up-expanded-tool");
            await JumpAsync(up, container, "section-up-message");
            await WpfInput.ClickAsync(previous);
            await WpfInput.WaitAsync(() => viewer.VerticalOffset == 0, "Previous message did not align.");
        }
        finally
        {
            window.Close();
        }
    });

    private static bool AtBottom(ScrollViewer viewer) => viewer.ScrollableHeight - viewer.VerticalOffset < 1;
    private static string Lines(int count) => string.Concat(Enumerable.Range(1, count).Select(index => $"Line {index:D2} / 长消息第{index:D2}行 — public projection, not model execution 公开投影非模型执行\n"));
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (DependencyObject descendant in Descendants(child)) yield return descendant;
        }
    }
}
