using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgentLib;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.WpfShell.Tests;

[WpfTestClass]
public sealed class WpfTokenUsageTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task ChatUsageRefreshesUnsavedRepliesAndCollapsesOnCloseAsync() => WithWindowAsync(async (window, main, _) =>
    {
        var chat = main.ChatViewModel;
        using var first = new MessageItemViewModel(Reply());
        using var second = new MessageItemViewModel(Reply());
        chat.Messages.Add(first);
        var usage = await OpenChatSettingsAsync(window, chat);
        var panel = (Expander)usage.FindName("UsagePanel");
        Assert.IsFalse(panel.IsExpanded);
        panel.IsExpanded = true;
        window.UpdateLayout();
        var summary = (TextBlock)usage.FindName("Summary");
        StringAssert.Contains(summary.Text, "123");
        Assert.IsFalse(((FrameworkElement)usage.FindName("Periods")).IsVisible);
        Assert.IsFalse(((Button)usage.FindName("LoadMonth")).IsVisible);

        chat.Messages.Add(second);
        await ClickAsync((Button)usage.FindName("Refresh"));
        await WpfInput.WaitAsync(() => summary.Text.Contains("246"), "Refresh missed the second unsaved reply.");
        var selector = (ComboBox)usage.FindName("ViewSelector");
        Assert.AreEqual(3, selector.Items.Count);
        using var screenshots = new WpfScreenshotSession(window, TestContext);
        foreach (var mode in new[] { 0, 1, 2 })
        {
            selector.SelectedIndex = mode;
            var chart = (FrameworkElement)usage.FindName("Chart");
            chart.BringIntoView();
            await screenshots.CaptureAsync($"chat-usage-{mode}");
            Assert.IsTrue(chart.IsVisible);
        }

        chat.IsChatSettingsOpen = false;
        await WpfInput.WaitAsync(() => !usage.IsVisible, "Chat settings did not close.");
        Assert.IsFalse(panel.IsExpanded);
    });

    [TestMethod]
    public Task ChangingSessionCollapsesChatUsageAsync() => WithWindowAsync(async (window, main, root) =>
    {
        var chat = main.ChatViewModel;
        var manager = new CopilotChatManager();
        await manager.AppendMessageAsync(Reply());
        var sessionId = manager.SelectedSession.SessionId;
        await new FileCopilotChatSessionStore(Path.Combine(root, "Sessions")).SaveSessionAsync(manager.SelectedSession, null);
        await main.SessionListViewModel.LoadAsync();
        var target = main.SessionListViewModel.Sessions.Single(item => item.SessionId == sessionId);
        var usage = await OpenChatSettingsAsync(window, chat);
        var panel = (Expander)usage.FindName("UsagePanel");
        panel.IsExpanded = true;
        Assert.IsTrue(panel.IsExpanded);

        Assert.IsTrue(main.OpenSessionCommand.CanExecute(target));
        main.OpenSessionCommand.Execute(target);
        await WpfInput.WaitAsync(() => main.ChatViewModel.CurrentSessionId == sessionId, "Session did not change.");
        Assert.IsFalse(panel.IsExpanded);
    });

    [TestMethod]
    public Task SettingsUsageLoadsSavedRepliesAndResetsMonthOnReopenAsync() => WithWindowAsync(async (window, main, root) =>
    {
        var manager = new CopilotChatManager();
        await manager.AppendMessageAsync(Reply());
        var store = new FileCopilotChatSessionStore(Path.Combine(root, "Sessions"));
        await store.SaveSessionAsync(manager.SelectedSession, null);
        main.OpenSettingsCommand.Execute(null);
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        var settings = Descendants(window).OfType<SettingsView>().Single();
        var usage = (UserControl)settings.FindName("SettingsUsage");
        Assert.AreSame(main.SettingsViewModel, usage.DataContext);
        var panel = (Expander)usage.FindName("UsagePanel");
        var periods = (ListBox)usage.FindName("Periods");
        var refresh = (Button)usage.FindName("Refresh");
        var results = (FrameworkElement)usage.FindName("Results");
        var status = (TextBlock)usage.FindName("Status");
        Assert.IsFalse(panel.IsExpanded);
        Assert.AreEqual(0, periods.Items.Count);

        async Task WaitForPeriodsAsync(int count)
        {
            await WpfInput.WaitAsync(() => refresh.IsEnabled && periods.Items.Count == count, $"Expected {count} usage periods.");
            window.UpdateLayout();
            Assert.IsTrue(results.IsVisible, status.Text);
        }

        panel.IsExpanded = true;
        await WaitForPeriodsAsync(3);
        periods.SelectedIndex = 0;
        StringAssert.Contains(((TextBlock)usage.FindName("Summary")).Text, "123");
        var selector = (ComboBox)usage.FindName("ViewSelector");
        var ranking = (ListBox)usage.FindName("Ranking");
        var chart = (FrameworkElement)usage.FindName("Chart");
        selector.SelectedIndex = 1;
        Assert.AreEqual(1, ranking.Items.Count);
        ranking.SelectedIndex = 0;
        Assert.IsTrue(chart.IsVisible);
        selector.SelectedIndex = 2;
        Assert.AreEqual(1, ranking.Items.Count);
        selector.SelectedIndex = 0;
        Assert.IsFalse(ranking.IsVisible);
        Assert.IsTrue(chart.IsVisible);

        var month = (Button)usage.FindName("LoadMonth");
        var original = Lang.Current.IetfLanguageTag;
        try
        {
            Lang.SwitchLanguage("en");
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(Lang.Current.TokenUsage.LoadMonth, month.ToolTip);
            Assert.AreEqual(Lang.Current.TokenUsage.Trend, selector.SelectedItem);
            Assert.AreEqual(0, periods.SelectedIndex);
        }
        finally { Lang.SwitchLanguage(original); }
        await ClickAsync(month);
        await WaitForPeriodsAsync(4);
        Assert.AreEqual(3, periods.SelectedIndex);
        panel.IsExpanded = false;
        panel.IsExpanded = true;
        await WaitForPeriodsAsync(3);
    });

    private static CopilotChatMessage Reply()
    {
        var message = new CopilotChatMessage(ChatRole.Assistant, "reply");
        message.AppendUsageDetails(new UsageDetails { InputTokenCount = 100, CachedInputTokenCount = 40, OutputTokenCount = 23 });
        return message;
    }

    private static async Task<UserControl> OpenChatSettingsAsync(MainWindow window, ChatViewModel chat)
    {
        chat.IsChatSettingsOpen = true;
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        var settings = (ChatSettingsView)window.FindName("ChatSettingsPanel");
        var usage = (UserControl)settings.FindName("ChatUsage");
        Assert.AreSame(chat, usage.DataContext);
        Assert.IsTrue(usage.IsVisible);
        return usage;
    }

    private static async Task ClickAsync(Button button)
    {
        button.BringIntoView();
        await button.Dispatcher.InvokeAsync(button.UpdateLayout, DispatcherPriority.ApplicationIdle);
        await WpfInput.ClickAsync(button);
    }

    private static Task WithWindowAsync(Func<MainWindow, MainViewModel, string, Task> test) => WpfTestClassAttribute.RunUiAsync(async () =>
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "AgentConfiguration.json"),
            """{"PrimaryModel":"Offline","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline-test","ModelDefinitions":[{"ModelName":"Offline","ModelId":"offline","Provider":"openai"}]}]}""");
        var window = (MainWindow)await ((App)Application.Current).OpenAsync(["--data-directory", root]);
        var main = (MainViewModel)window.DataContext;
        window.Closing += (_, args) => args.Cancel = false;
        try { await test(window, main, root); }
        finally { window.Close(); await main.DisposeAsync(); }
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
