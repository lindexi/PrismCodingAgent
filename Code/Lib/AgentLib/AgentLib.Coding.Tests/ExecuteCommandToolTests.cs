using AgentLib.Coding.Settings;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders.Fakes;
using AgentLib.Logging.Sessions;
using AgentLib.Model;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class ExecuteCommandToolTests
{
    [TestMethod]
    public void DownloadPresentationShowsFullUrlAndOutputOptions()
    {
        var registration = ExecuteCommandTool.CreateRegistration(ToolRegistrationTestContext.Create());
        var presentation = registration.CreatePresentation!(new AIFunctionArguments
        {
            ["argv"] = new[] { "download", "https://example.com/file?token=test&v=2", "-o", "my file.pdf", "--overwrite" },
        });

        Assert.AreEqual("download https://example.com/file?token=test&v=2 -o \"my file.pdf\" --overwrite", presentation.PrimaryText);
    }

    [TestMethod]
    public void WorkTaskSummaryDoesNotIncludeMessageBody()
    {
        var registration = ExecuteCommandTool.CreateRegistration(ToolRegistrationTestContext.Create());
        var presentation = registration.CreatePresentation!(new AIFunctionArguments
        {
            ["argv"] = new[] { "worktask", "agent", "send", "reviewer", "--", "first line\nsecond line" },
        });

        Assert.AreEqual("worktask agent send reviewer -- …", presentation.PrimaryText);
    }

    [TestMethod]
    public void CommandTooltipIncludesTrailingArgumentsAndWorkingDirectory()
    {
        var registration = ExecuteCommandTool.CreateRegistration(ToolRegistrationTestContext.Create());
        var presentation = registration.CreatePresentation!(new AIFunctionArguments
        {
            ["argv"] = new[] { "git", "diff", "--stat", "--", "one.cs", "two.cs" },
            ["workingDirectory"] = "src",
        });

        Assert.AreEqual($"git diff --stat -- one.cs two.cs{Environment.NewLine}workingDirectory: src", presentation.FullTargetText);
    }

    [TestMethod]
    public async Task GitDiffWithoutWorkspaceReturnsWorkspaceError()
    {
        AIFunction tool = CreateTool();

        object? result = await tool.InvokeAsync(new AIFunctionArguments { ["argv"] = new[] { "git", "diff" } });

        StringAssert.Contains(Assert.IsInstanceOfType<string>(result), "请先选择工作区");
    }

    [TestMethod]
    [DataRow("git diff", "--stat")]
    [DataRow("git", "diff-tree")]
    public async Task InexactCommandReturnsAnUnknownCommandError(string command, string subcommand)
    {
        AIFunction tool = CreateTool();

        object? result = await tool.InvokeAsync(new AIFunctionArguments { ["argv"] = new[] { command, subcommand } });

        StringAssert.Contains(Assert.IsInstanceOfType<string>(result), "未找到匹配的内建命令");
    }

    [TestMethod]
    public async Task RemoteQueryIsUnavailableWhenDisabledInGlobalSettings()
    {
        var tool = CreateTool(new CodingChatShellSettings { IsWindowsSandboxEnabled = false });

        var result = await InvokeAsync(tool, "winremoteshell", "ls");

        StringAssert.StartsWith(Assert.IsInstanceOfType<string>(result), $"<MetaData>{Environment.NewLine}状态: 不可用");
    }

    [TestMethod]
    public async Task RemoteQueryUsesTheClientSpecifiedByGlobalSettings()
    {
        string missingClient = Path.Combine(Path.GetTempPath(), $"missing-winremoteshell-{Guid.NewGuid():N}.exe");
        var tool = CreateTool(new CodingChatShellSettings { WindowsSandboxToolPath = missingClient });

        var result = await InvokeAsync(tool, "winremoteshell", "ps", "--json");

        StringAssert.StartsWith(Assert.IsInstanceOfType<string>(result), $"<MetaData>{Environment.NewLine}状态: 启动失败");
    }

    [TestMethod]
    [DataRow("server")]
    [DataRow("apply-update")]
    [DataRow("SERVER")]
    public async Task RemoteCommandRejectsServerSubcommands(string subcommand)
    {
        var tool = CreateTool(new CodingChatShellSettings());

        var result = await InvokeAsync(tool, "winremoteshell", subcommand);

        StringAssert.StartsWith(Assert.IsInstanceOfType<string>(result), $"<MetaData>{Environment.NewLine}状态: 参数错误");
    }

    [TestMethod]
    [DataRow("exec")]
    [DataRow("update")]
    [DataRow("future-command")]
    [DataRow("--help")]
    public async Task RemoteCommandForwardsOtherSubcommands(string subcommand)
    {
        string missingClient = Path.Combine(Path.GetTempPath(), $"missing-winremoteshell-{Guid.NewGuid():N}.exe");
        var tool = CreateTool(new CodingChatShellSettings { WindowsSandboxToolPath = missingClient });

        var result = await InvokeAsync(tool, "winremoteshell", subcommand);

        StringAssert.StartsWith(Assert.IsInstanceOfType<string>(result), $"<MetaData>{Environment.NewLine}状态: 启动失败");
    }

    [TestMethod]
    [DataRow(new[] { "ps", "--json" }, new[] { "ps", "--server", "default.example:12399", "--json" })]
    [DataRow(new[] { "ls", "path with spaces", "--server", "other.example:12399" },
        new[] { "ls", "path with spaces", "--server", "other.example:12399" })]
    [DataRow(new[] { "ps", "--server=other.example:12399" }, new[] { "ps", "--server=other.example:12399" })]
    [DataRow(new[] { "ls", "--", "--server" }, new[] { "ls", "--server", "default.example:12399", "--", "--server" })]
    [DataRow(new[] { "exec", "--", "dotnet.exe", "--server", "server" },
        new[] { "exec", "--server", "default.example:12399", "--", "dotnet.exe", "--server", "server" })]
    [DataRow(new[] { "--help" }, new[] { "--help" })]
    public void RemoteCommandUsesConfiguredServerOnlyWhenNotSpecified(string[] arguments, string[] expected)
    {
        var settings = new CodingChatShellSettings { WindowsSandboxServerAddress = "default.example:12399" };

        var startInfo = WinRemoteShellCommand.CreateStartInfo(settings, arguments);

        CollectionAssert.AreEqual(expected, startInfo.ArgumentList.ToArray());
    }

    [TestMethod]
    [DataRow(new[] { "dotnet", "package", "search", "Example" }, "请先选择工作区")]
    [DataRow(new[] { "package", "versions", "Example" }, "请先选择工作区")]
    [DataRow(new[] { "dotnet", "package", "search" }, "请提供一个有效查询词")]
    [DataRow(new[] { "package", "versions" }, "只接受一个有效的包 ID")]
    [DataRow(new[] { "dotnet", "sdk", "list", "--help" }, "不接受额外参数")]
    [DataRow(new[] { "dotnet", "new", "console" }, "请先选择工作区")]
    public async Task DotNetCommandRoutesToItsValidator(string[] argv, string expected)
    {
        var result = await InvokeAsync(CreateTool(), argv);

        StringAssert.Contains(Assert.IsInstanceOfType<string>(result), expected);
    }

    [TestMethod]
    [DataRow(new[] { "dotnet package search", "Example" })]
    [DataRow(new[] { "dotnet", "package search", "Example" })]
    [DataRow(new[] { "dotnet", "package", "searching", "Example" })]
    [DataRow(new[] { "dotnet", "package", "versions", "Example" })]
    [DataRow(new[] { "package", "versions-more", "Example" })]
    [DataRow(new[] { "dotnet", "sdk", "listing" })]
    [DataRow(new[] { "dotnet", "newer" })]
    [DataRow(new[] { "DOTNET", "sdk", "list" })]
    [DataRow(new[] { "dotnet", "build" })]
    public async Task DotNetCommandDoesNotMatchPartialOrUnlistedTokens(string[] argv)
    {
        var result = await InvokeAsync(CreateTool(), argv);

        StringAssert.Contains(Assert.IsInstanceOfType<string>(result), "未找到匹配的内建命令");
    }

    private static ValueTask<object?> InvokeAsync(AIFunction tool, params string[] argv) =>
        tool.InvokeAsync(new AIFunctionArguments { ["argv"] = argv });

    private static AIFunction CreateTool(CodingChatShellSettings? settings = null)
    {
        string storagePath = Path.Combine(Path.GetTempPath(), $"command-tests-{Guid.NewGuid():N}");
        var session = new CopilotChatSession(new FileSessionStorage(storagePath));
        var context = new CodingRunContext(new CodingToolContext { Session = session, Settings = settings },
            new FakeChatClient(), CopilotChatMessage.CreateAssistant(string.Empty, isPresetInfo: false));
        return (AIFunction)ExecuteCommandTool.CreateRegistration(context).Tool;
    }
}
