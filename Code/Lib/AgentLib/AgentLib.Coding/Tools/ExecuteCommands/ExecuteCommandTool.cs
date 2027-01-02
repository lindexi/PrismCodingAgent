using System.ComponentModel;
using System.Text.Json;
using AgentLib.Model;
using AgentLib.Tools;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tools.ExecuteCommands;

internal sealed class ExecuteCommandTool
{
    private readonly IReadOnlyList<ICommandHandler> _handlers;
    private readonly string? _workspacePath;

    private ExecuteCommandTool(CodingRunContext context)
    {
        _workspacePath = context.WorkspacePath;
        List<ICommandHandler> handlers =
        [
            new DownloadCommand(_workspacePath),
            new DocumentCommand(),
            new GitCommand(context.Session.Logger),
            new GitHub.GitHubCommand(context.HttpClient, context.Settings?.GitHubToken),
            new WinRemoteShellCommand(context),
            new DotNetCommand(context.Session.Logger),
            new SubAgentListCommand(context.Session),
        ];
        if (context.ToolContext.Application is { } application)
        {
            handlers.Add(new WorkTaskCommand(application, context.Session));
        }

        _handlers = handlers;
    }

    internal static ToolRegistration CreateRegistration(CodingRunContext context)
    {
        var tool = new ExecuteCommandTool(context);
        return new ToolRegistration
        (
            AIFunctionFactory.Create
            (
                tool.RunAsync, new AIFunctionFactoryOptions
                {
                    Name = "ExecuteCommand",
                    Description = "执行命令。输入 `help` 查询用法。",
                    MarshalResult = static (result, _, _) => ValueTask.FromResult(result),
                }
            ), CreatePresentation
        );
    }

    private static ToolCallPresentation CreatePresentation(IDictionary<string, object?> arguments)
    {
        arguments.TryGetValue("argv", out object? value);
        IEnumerable<string?> argv = value switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray()
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null),
            IEnumerable<string?> strings => strings,
            _ => [],
        };

        const int maxArguments = 5;
        string[] formatted = argv.OfType<string>().Select(FormatArgument).ToArray();
        string command = string.Join(" ", formatted);
        string summary = formatted.Length > maxArguments
            ? $"{string.Join(" ", formatted, 0, maxArguments)} …"
            : command;
        if (arguments.TryGetValue("workingDirectory", out var directory) && !string.IsNullOrWhiteSpace(directory?.ToString()))
        {
            command += $"{Environment.NewLine}workingDirectory: {directory}";
        }
        return new ToolCallPresentation(summary, null, command);
    }

    private static string FormatArgument(string argument) =>
        argument.Length == 0 || argument.Any(char.IsWhiteSpace)
            ? $"\"{argument.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)}\""
            : argument;

    private Task<string> RunAsync
    (
        [Description("命令、子命令和参数逐项传入，含空格的参数不拆分。")]
        string[]? argv = null,
        [Description("工作目录。相对路径以当前工作区为基准，留空则使用当前工作区。")]
        string? workingDirectory = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (argv is null || argv.Length == 0)
        {
            return Task.FromResult(GetHelp([]));
        }

        if (argv[0] == "help")
        {
            return Task.FromResult(GetHelp(argv.AsSpan(1)));
        }

        foreach (ICommandHandler handler in _handlers)
        {
            if (handler.CanHandle(argv))
            {
                string? directory = string.IsNullOrWhiteSpace(workingDirectory)
                    ? _workspacePath
                    : Path.Combine(_workspacePath ?? string.Empty, workingDirectory);
                return handler.RunAsync(argv, directory, cancellationToken);
            }
        }

        return Task.FromResult(CommandResult.Format("参数错误", detail: "未找到匹配的内建命令。"));
    }

    private string GetHelp(ReadOnlySpan<string> topics)
    {
        if (topics.IsEmpty)
        {
            var summaries = _handlers.Select(handler => $"{handler.Topic}：{handler.Summary}");
            return CommandResult.Format
            (
                "成功", "help", detail: string.Join
                (
                    Environment.NewLine,
                    summaries.Prepend("在 `help` 后加上主题名查看详细用法。")
                )
            );
        }

        if (topics is [string topic])
        {
            foreach (ICommandHandler handler in _handlers)
            {
                if (handler.Topic == topic)
                {
                    return CommandResult.Format("成功", "help", detail: handler.Usage);
                }
            }
        }

        return CommandResult.Format("参数错误", "help", detail: "请从 [\"help\"] 返回的目录中选择一个主题。");
    }
}