using AgentLib.Coding;
using AgentLib.Coding.Settings;
using AgentLib.Coding.Tools;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.ViewModels;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class GitHubSettingsTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// 使用当前用户的个人访问令牌访问真实 GitHub 后台。常规测试不应执行，
    /// 仅在获得授权后使用 TestCategory=GitHubLiveApi 单独运行。
    /// </summary>
    [TestMethod]
    [TestCategory("GitHubLiveApi")]
    [DataRow(new[] { "gh", "issue", "list", "-R", "dotnet/wpf", "--state", "closed", "--search", "in:title WPF", "--limit", "5" })]
    [DataRow(new[] { "gh", "pr", "list", "--repo", "dotnet/wpf", "-s", "merged", "-S", "in:title winforms", "-L", "10" })]
    [DataRow(new[] { "gh", "issue", "view", "2493", "-R", "dotnet/wpf" })]
    [DataRow(new[] { "gh", "issue", "view", "https://github.com/dotnet/wpf/issues/2493", "--comments" })]
    [DataRow(new[] { "gh", "pr", "view", "https://github.com/dotnet/wpf/pull/8757" })]
    [DataRow(new[] { "gh", "pr", "view", "8757", "--repo", "dotnet/wpf", "-c" })]
    [DataRow(new[] { "gh", "pr", "diff", "8757", "-R", "dotnet/wpf" })]
    [DataRow(new[] { "gh", "pr", "diff", "https://github.com/dotnet/wpf/pull/8757", "--patch" })]
    public async Task ExecuteCommandQueriesWpfRepositoryAsync(string[] argv)
    {
        var cancellationToken = TestContext.CancellationToken;
        var service = new CodingChatSettingsService(CodingChatRoomPaths.CreateForCurrentUser());
        var settings = await service.LoadShellSettingsAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(settings.GitHubToken)) return;

        string output = await ExecuteAsync(argv, settings);

        string? body = output.Split("</MetaData>", 2).ElementAtOrDefault(1);
        Assert.IsFalse(string.IsNullOrWhiteSpace(body), "GitHub 命令未返回正文。");
        TestContext.WriteLine($"GitHub 查询验证通过：{string.Join(' ', argv)}");
    }

    [TestMethod]
    [DataRow(new[] { "help", "gh" })]
    [DataRow(new[] { "gh" })]
    [DataRow(new[] { "gh", "help" })]
    [DataRow(new[] { "gh", "--help" })]
    public async Task GitHubHelpDescribesPullRequestDiffAsync(string[] argv)
    {
        string output = await ExecuteAsync(argv, new CodingChatShellSettings());

        StringAssert.Contains(output, "gh pr diff");
    }

    private async Task<string> ExecuteAsync(string[] argv, CodingChatShellSettings settings)
    {
        var cancellationToken = TestContext.CancellationToken;
        using var http = new HttpClient();
        using var chat = new FakeChatClient();
        await using var agent = new CodingAgent();
        var tools = new CodingToolContext
        {
            Session = new CopilotChatSession(new FileSessionStorage(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString("N")))),
            Settings = settings,
            HttpClient = http,
        };
        var context = new CodingRunContext(tools, chat, CopilotChatMessage.CreateAssistant(string.Empty, isPresetInfo: false));
        AIFunction? command = null;
        chat.OnGetStreamingResponseAsync = (_, options, _) =>
        {
            command = options?.Tools?.OfType<AIFunction>().Single(tool => tool.Name == "ExecuteCommand");
            return AsyncEnumerable.Repeat(new ChatResponseUpdate(ChatRole.Assistant, "OK"), 1);
        };
        var run = await agent.RunAsync(context, [new TextContent("gh")], cancellationToken);
        await run.CompletionTask;
        Assert.IsNotNull(command);

        var arguments = new AIFunctionArguments { ["argv"] = argv };
        var result = await command.InvokeAsync(arguments, cancellationToken);
        string output = Assert.IsInstanceOfType<string>(result);
        StringAssert.Contains(output, "状态: 成功", output);
        return output;
    }

    [TestMethod]
    [DataRow(" new-token ", "new-token")]
    [DataRow("", null)]
    public async Task WhenSavingTokenThenNewViewModelLoadsUpdatedValue(string input, string? expected)
    {
        string root = Path.Join(Path.GetTempPath(), "PrismGitHubTests", Guid.NewGuid().ToString("N"));
        await using var app = await WorkTaskTestHost.OpenAsync(CodingChatRoomPaths.Create(root));
        var settings = new SettingsViewModel(app, static () => { });
        await settings.LoadAsync();
        settings.LanguageTag = Lang.Current.IetfLanguageTag;
        settings.GitHubToken = "old-token";
        await ((SimpleAsyncCommand)settings.SaveCommand).ExecuteAsync();

        settings.GitHubToken = input;
        await ((SimpleAsyncCommand)settings.SaveCommand).ExecuteAsync();
        var reloaded = new SettingsViewModel(app, static () => { });
        await reloaded.LoadAsync();

        Assert.AreEqual(expected, reloaded.GitHubToken);
    }
}
