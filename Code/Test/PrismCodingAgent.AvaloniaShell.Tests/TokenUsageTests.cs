using AgentLib;
using AgentLib.Logging.Sessions;
using PrismCodingAgent.CodingShell.Localizations;
using AgentLib.Model;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Services.Usage;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class TokenUsageTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void CacheRateShouldWeightReportedInputAndExcludeUnknownCache()
    {
        static TokenRow Row(long input, long? cached) => new(default, TokenAmounts.From(new UsageDetails
        {
            InputTokenCount = input, CachedInputTokenCount = cached, OutputTokenCount = 1, ReasoningTokenCount = 1
        }), default, string.Empty, null, null);

        var sum = TokenAmounts.Sum([Row(10, 0), Row(90, 80), Row(100, null)]);
        Assert.AreEqual(new TokenAmounts(203, 200, 3, 80, 3, 100), sum);
        Assert.AreEqual(0.8, sum.HitRate);
    }

    [TestMethod]
    public void SundayShouldIncludePreviousMondayAcrossYearBoundary()
    {
        CollectionAssert.AreEqual(new[] { new DateTime(2026, 1, 3, 23, 0, 0), new DateTime(2026, 1, 4),
            new DateTime(2025, 12, 29), new DateTime(2026, 1, 1) },
            TokenUsageStatistics.PeriodStarts(new DateTime(2026, 1, 4), true));
    }

    [TestMethod]
    public void MondayShouldIncludeLastHourButNotLoadMonthByDefault()
    {
        var now = new DateTime(2026, 1, 26, 0, 25, 0);
        CollectionAssert.AreEqual(new[] { now.AddHours(-1), now.Date, now.Date }, TokenUsageStatistics.PeriodStarts(now, false));
    }

    [TestMethod]
    public async Task SavedSnapshotsShouldCountOriginalReplyOnce()
    {
        var path = Directory.CreateTempSubdirectory().FullName;
        var store = new FileCopilotChatSessionStore(path);
        var manager = new CopilotChatManager();
        var message = new CopilotChatMessage(ChatRole.Assistant, "reply");
        message.AppendUsageDetails(new UsageDetails { TotalTokenCount = 10 });
        message.AppendUsageDetails(new UsageDetails { TotalTokenCount = 20 });
        await manager.AppendMessageAsync(message);
        await store.SaveSessionAsync(manager.SelectedSession, null);
        manager.CreateNewSession();
        await manager.AppendMessageAsync(message.Clone());
        await store.SaveSessionAsync(manager.SelectedSession, null);

        var result = await TokenUsageStatistics.ReadAsync(path, DateTime.Today, DateTime.Today.AddDays(1), null, new Progress<(int, int)>(), CancellationToken.None);
        Assert.AreEqual(30L, result.Rows.Single().Amounts.Total);
    }

    [TestMethod]
    public void BillionTokensShouldStillDisplayInMillions()
    {
        Assert.AreEqual("1000M", TokenAmounts.Compact(1_000_000_000));
    }

    [TestMethod]
    public void MissingCacheShouldNotReportZeroPercent()
    {
        var usage = TokenAmounts.From(new UsageDetails { InputTokenCount = 500, OutputTokenCount = 20 });
        Assert.IsNull(usage.HitRate);
    }

    [TestMethod]
    public async Task ChatShouldUseUnsavedReplyAndCollapseWhenClosed()
    {
        const string configuration = """{"PrimaryModel":"Offline","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline-test","ModelDefinitions":[{"ModelName":"Offline","ModelId":"offline","Provider":"openai"}]}]}""";
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext, configuration);
        foreach (var cached in new[] { 40, 60, 75, 90, 65, 80 })
        {
            var message = new CopilotChatMessage(ChatRole.Assistant, "reply");
            message.AppendUsageDetails(new UsageDetails { InputTokenCount = 100, CachedInputTokenCount = cached, OutputTokenCount = 23 });
            await session.Model.ActiveWorkTask.Runtime!.ChatManager.AppendMessageAsync(message);
        }
        session.Model.ChatViewModel.IsChatSettingsOpen = true;
        session.Window.UpdateLayout();
        var view = session.Window.GetVisualDescendants().OfType<ChatSettingsView>().Single()
            .GetVisualDescendants().OfType<TokenUsageView>().Single();
        var panel = view.FindControl<Expander>("UsagePanel")!;
        panel.IsExpanded = true;
        session.Window.UpdateLayout();
        StringAssert.Contains(view.FindControl<TextBlock>("Summary")!.Text, "738");
        var selector = view.FindControl<ComboBox>("ViewSelector")!;
        panel.BringIntoView();
        session.Capture("per-reply");
        selector.SelectedIndex = 1;
        session.Capture("cumulative");
        selector.SelectedIndex = 2;
        session.Capture("cache-rate");
        Assert.IsTrue(view.FindControl<TokenUsageChart>("Chart")!.IsVisible);
        session.Model.ChatViewModel.IsChatSettingsOpen = false;
        session.Window.UpdateLayout();
        Assert.IsFalse(panel.IsExpanded);
    }

    [TestMethod]
    public async Task SettingsShouldLoadOnExpansionAndSwitchViews()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext);
        var runtime = session.Model.ActiveWorkTask.Runtime!;
        var message = new CopilotChatMessage(ChatRole.Assistant, "reply");
        message.AppendUsageDetails(new UsageDetails { TotalTokenCount = 1200, InputTokenCount = 1000, CachedInputTokenCount = 840, OutputTokenCount = 200 });
        await runtime.ChatManager.AppendMessageAsync(message);
        await new FileCopilotChatSessionStore(runtime.Paths.SessionDirectory.FullName).SaveSessionAsync(runtime.ChatManager.SelectedSession, null);
        await session.ClickAndWaitAsync(session.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SettingsButton"));
        var settings = session.Window.GetVisualDescendants().OfType<SettingsView>().Single();
        var view = settings.GetVisualDescendants().OfType<TokenUsageView>().Single();
        var panel = view.FindControl<Expander>("UsagePanel")!;
        Assert.IsFalse(panel.IsExpanded);
        panel.IsExpanded = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        async Task WaitForUsageAsync()
        {
            while (!view.FindControl<Button>("Refresh")!.IsEnabled)
            {
                await Task.Delay(20, timeout.Token);
                Dispatcher.UIThread.RunJobs();
            }
            session.Window.UpdateLayout();
        }
        await WaitForUsageAsync();
        var periods = view.FindControl<ListBox>("Periods")!;
        Assert.AreEqual(3, periods.ItemCount);
        periods.SelectedIndex = 0;
        var selector = view.FindControl<ComboBox>("ViewSelector")!;
        var ranking = view.FindControl<ListBox>("Ranking")!;
        Assert.IsTrue(view.FindControl<StackPanel>("Results")!.IsVisible, view.FindControl<TextBlock>("Status")!.Text);
        selector.SelectedIndex = 1;
        Assert.AreEqual(1, ranking.ItemCount);
        ranking.SelectedIndex = 0;
        Assert.IsTrue(view.FindControl<TokenUsageChart>("Chart")!.IsVisible);
        session.Window.UpdateLayout();
        panel.BringIntoView();
        session.Capture("sessions");
        selector.SelectedIndex = 2;
        Assert.AreEqual(1, ranking.ItemCount);
        session.Capture("tasks");
        var original = Lang.Current.IetfLanguageTag;
        try
        {
            foreach (var tag in Lang.SupportedLanguageTags)
            {
                Lang.SwitchLanguage(tag);
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(Lang.Current.TokenUsage.Hour, ((UsagePeriod)periods.Items[0]!).Label);
                Assert.AreEqual(Lang.Current.TokenUsage.Tasks, selector.SelectedItem);
                Assert.AreEqual(Lang.Current.TokenUsage.LoadMonth, ToolTip.GetTip(view.FindControl<Button>("LoadMonth")!));
            }
        }
        finally { Lang.SwitchLanguage(original); }
        selector.SelectedIndex = 0;
        panel.BringIntoView();
        session.Capture("token-usage");
        session.Click(view.FindControl<Button>("LoadMonth")!);
        await WaitForUsageAsync();
        Assert.AreEqual(4, periods.ItemCount);
        Assert.AreEqual(3, periods.SelectedIndex);
        session.Capture("token-month");
        panel.IsExpanded = false;
        panel.IsExpanded = true;
        await WaitForUsageAsync();
        Assert.AreEqual(3, periods.ItemCount);
    }
}
