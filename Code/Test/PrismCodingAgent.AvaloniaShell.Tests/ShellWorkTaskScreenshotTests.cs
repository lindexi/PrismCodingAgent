using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

/// <summary>通过真实鼠标和键盘输入检查工作任务导航与搜索，并保留截图。</summary>
[AvaloniaTestClass]
public sealed class ShellWorkTaskScreenshotTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task WorkTaskAgentPromptShouldGrowToItsLimitAndShrinkWhenCleared()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext);
        await session.ConfigureOfflineModelAsync();
        session.Click(session.Window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "OpenChatSettingsButton"));
        var prompt = session.Window.GetVisualDescendants().OfType<TextBox>()
            .Single(box => box.Name == "WorkTaskAgentSystemPromptInput");

        double MeasureHeight(int lines)
        {
            prompt.Text = string.Join(Environment.NewLine, Enumerable.Repeat("Review changes", lines));
            session.Window.UpdateLayout();
            return prompt.Bounds.Height;
        }

        double mediumHeight = MeasureHeight(8);
        Assert.IsGreaterThan(prompt.MinHeight, mediumHeight);
        Assert.IsLessThan(prompt.MaxHeight, mediumHeight);
        Assert.AreEqual(prompt.MaxHeight, MeasureHeight(40));
        Assert.AreEqual(prompt.MinHeight, MeasureHeight(0));
    }

    [TestMethod]
    public async Task ChatSettingsShouldSaveTheCurrentTaskAgentPrompt()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext);
        await session.ConfigureOfflineModelAsync();
        session.Click(session.Window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "OpenChatSettingsButton"));
        const string firstLine = "请先概括本次改动的目的，再按影响程度列出问题。";
        const string secondLine = "每个问题请标注文件名和行号，说明影响并给出具体的修改建议。";
        var workTaskAgent = new WorkTaskAgentInfo
        {
            Name = "代码审查助手",
            Description = "检查代码改动，关注可读性与可维护性",
            SystemPrompt = firstLine + Environment.NewLine + secondLine
        };
        void EnterText(string name, string text)
        {
            session.Click(session.Window.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == name));
            session.Window.KeyTextInput(text);
        }

        EnterText("WorkTaskAgentNameInput", workTaskAgent.Name);
        EnterText("WorkTaskAgentDescriptionInput", workTaskAgent.Description);
        EnterText("WorkTaskAgentSystemPromptInput", firstLine);
        session.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        session.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        session.Window.KeyTextInput(secondLine);
        session.Capture("work-task-agent");

        await session.ClickAndWaitAsync(session.Window.GetVisualDescendants().OfType<Button>()
            .Single(button => ReferenceEquals(button.Command, session.Model.SaveWorkTaskAgentCommand)));

        var task = session.Model.ActiveWorkTask;
        task.EditedWorkTaskAgent.SystemPrompt = "Unsaved draft";
        Assert.AreEqual(workTaskAgent, session.Model.Application.WorkTasks.Single().Info.WorkTaskAgent);
        Assert.AreSame(task.WorkTask, task.Runtime?.Controller.WorkTask);
    }

    [TestMethod]
    public async Task WorkTasksShouldCreateSwitchSearchAndRestoreThroughUserInput()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext,
            """{"PrimaryModel":"Offline navigation model","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline-test","ModelDefinitions":[{"ModelName":"Offline navigation model","ModelId":"offline-navigation","Provider":"openai"}]}]}""");
        string mainScreenshot = session.Capture("main-window");
        Assert.IsGreaterThan(0L, new FileInfo(mainScreenshot).Length);
        var original = session.Model.ActiveWorkTask;

        Button create = session.Window.GetVisualDescendants().OfType<Button>()
            .Single(button => ReferenceEquals(button.Command, session.Model.CreateWorkTaskCommand));
        await session.ClickAndWaitAsync(create);
        session.Capture("task-created");
        Assert.HasCount(2, session.Model.WorkTasks);
        var created = session.Model.ActiveWorkTask;
        Assert.AreNotSame(original, created);

        Button TaskButton(object task) => session.Window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Classes.Contains("TaskSelect") && ReferenceEquals(button.CommandParameter, task));
        int VisibleTaskCount() => session.Window.GetVisualDescendants().OfType<Button>()
            .Count(button => button.Classes.Contains("TaskSelect") && button.IsVisible);

        session.Click(TaskButton(original));
        session.Capture("switched-to-original");
        Assert.AreSame(original, session.Model.ActiveWorkTask);
        session.Click(TaskButton(created));
        session.Capture("switched-to-created");
        Assert.AreSame(created, session.Model.ActiveWorkTask);

        TextBox search = session.Window.GetVisualDescendants().OfType<TextBox>()
            .Single(box => box.PlaceholderText == Lang.Current.WorkTask.Search);
        session.Click(search);
        session.Window.KeyTextInput(original.DisplayName);
        session.Capture("search-match");
        Assert.AreEqual(1, VisibleTaskCount());
        Assert.AreSame(original, TaskButton(original).CommandParameter);

        session.Window.KeyTextInput("-no-such-task");
        session.Capture("search-empty");
        Assert.AreEqual(0, VisibleTaskCount());
        Assert.AreSame(created, session.Model.ActiveWorkTask);

        session.Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        session.Window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
        session.Window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        session.Window.KeyReleaseQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        session.Capture("search-cleared");
        Assert.AreEqual(string.Empty, search.Text);
        Assert.AreEqual(2, VisibleTaskCount());
        Assert.AreSame(created, session.Model.ActiveWorkTask);
    }
}
