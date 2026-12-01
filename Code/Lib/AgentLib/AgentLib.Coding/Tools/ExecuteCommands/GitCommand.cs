using AgentLib.Logging;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class GitCommand(ISessionCopilotChatLogger logger) : ICommandHandler
{
    private static readonly string[] ControlledOptions = ["--output", "--ext-diff", "--textconv"];

    string ICommandHandler.Topic => "git";
    string ICommandHandler.Summary => "查看工作区的 Git 改动。";
    string ICommandHandler.Usage => """
        git diff [参数]：查看尚未暂存的改动；使用 --cached 查看已暂存的改动，使用 --stat 查看摘要。
        只查看指定文件： ["git", "diff", "--", "路径"]。
        git status [参数]：查看仓库状态；使用 --short 查看简洁状态，使用 --branch 显示分支。
        git log -n 10 --oneline：查看最近 10 条提交；可指定提交范围或用 -- 路径筛选。
        """;

    bool ICommandHandler.CanHandle(ReadOnlySpan<string> argv) => argv is ["git", "diff" or "status" or "log", ..];

    Task<string> ICommandHandler.RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory, CancellationToken cancellationToken)
    {
        string subcommand = argv.Span[1];
        string commandName = $"git {subcommand}";
        if (workingDirectory is null)
        {
            return Task.FromResult(CommandResult.Format("参数错误", commandName, detail: "请先选择工作区。"));
        }

        var startInfo = CommandProcess.CreateStartInfo("git", workingDirectory);
        string[] fixedArguments = ["--no-pager", "--no-optional-locks", "-c", "diff.autoRefreshIndex=false",
            "-c", "core.fsmonitor=false", subcommand];
        foreach (string argument in fixedArguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        bool canShowDiff = subcommand is "diff" or "log";
        if (canShowDiff)
        {
            startInfo.ArgumentList.Add("--no-ext-diff");
            startInfo.ArgumentList.Add("--no-textconv");
        }

        foreach (string argument in argv.Span[2..])
        {
            if (argument is null || argument.Contains('\0'))
            {
                return Task.FromResult(CommandResult.Format("参数错误", commandName, detail: "Git 参数不能为 null 或包含 NUL 字符。"));
            }

            if (canShowDiff && IsControlledOption(argument))
            {
                return Task.FromResult(CommandResult.Format("参数错误", commandName,
                    detail: "不支持输出到文件、外部差异工具或文本转换。与选项同名的路径请加 ./ 前缀。"));
            }

            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment["GIT_NO_LAZY_FETCH"] = "1";
        startInfo.Environment["GIT_ALLOW_PROTOCOL"] = string.Empty;
        return CommandProcess.RunAsync(startInfo, commandName, logger, cancellationToken);
    }

    private static bool IsControlledOption(string argument)
    {
        // Git 接受长选项缩写，因此只比较等号前的选项名。
        int separator = argument.IndexOf('=');
        ReadOnlySpan<char> option = separator < 0 ? argument.AsSpan() : argument.AsSpan(0, separator);
        if (option.Length <= 2) return false;
        foreach (string controlledOption in ControlledOptions)
        {
            if (controlledOption.AsSpan().StartsWith(option, StringComparison.Ordinal)) return true;
        }

        return false;
    }
}
