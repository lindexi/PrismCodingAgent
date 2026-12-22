using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgentLib.Coding.Tools.ExecuteCommands.GitHub;

internal sealed class GitHubCommand(HttpClient? httpClient, string? token) : ICommandHandler
{
    public string Topic => "gh";
    public string Summary => "查询 GitHub Issue 和拉取请求。";
    public string Usage => """
        gh issue list -R OWNER/REPO [--state open|closed|all] [--search 查询词] [--limit 1~100]
        gh pr list -R OWNER/REPO [--state open|closed|merged|all] [--search 查询词] [--limit 1~100]
        gh issue view 编号 -R OWNER/REPO [--comments]
        gh pr view 编号 -R OWNER/REPO [--comments]
        gh pr diff 编号 -R OWNER/REPO [--patch]
        列表默认查询 30 条开放项。--search 支持 GitHub 搜索语法，例如 "label:bug crash"。
        -R 也可写作 --repo。查看详情或差异时可用 GitHub 链接替代编号和仓库参数。
        示例：gh pr view https://github.com/dotnet/runtime/pull/123 --comments
        """;

    internal static string[]? GetWebCommandArguments(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.Host is not ("github.com" or "www.github.com") || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
            return null;

        var segments = uri.AbsolutePath.Trim('/').Split('/');
        if (segments is not [var owner, var name, ..]) return null;
        string repository = $"{owner}/{name}";
        if (!IsRepository(repository)) return null;

        if (segments.Length == 3)
        {
            return segments[2] switch
            {
                "issues" => ["gh", "issue", "list", "-R", repository],
                "pulls" => ["gh", "pr", "list", "-R", repository],
                _ => null,
            };
        }

        if (segments.Length < 4 || !int.TryParse(segments[3], out int number) || number <= 0) return null;
        return segments switch
        {
            [_, _, "issues", _] => ["gh", "issue", "view", number.ToString(), "-R", repository, "--comments"],
            [_, _, "pull", _] => ["gh", "pr", "view", number.ToString(), "-R", repository, "--comments"],
            [_, _, "pull", _, "files"] => ["gh", "pr", "diff", number.ToString(), "-R", repository],
            _ => null,
        };
    }

    private static bool IsRepository(string repository) => Regex.IsMatch(repository, @"\A[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+\z");

    public bool CanHandle(ReadOnlySpan<string> argv) => argv is ["gh", ..];

    public async Task<string> RunAsync(ReadOnlyMemory<string> argv, string? workingDirectory, CancellationToken cancellationToken)
    {
        if (argv.Span is ["gh"] or ["gh", "--help" or "help"])
        {
            return CommandResult.Format("成功", Topic, detail: Usage);
        }

        if (httpClient is null) return CommandResult.Format("不可用", Topic, detail: "当前会话未提供 HTTP 客户端。");

        var client = new GitHubClient(httpClient, token);
        try
        {
            var query = QueryAsync(client, argv.Span[1..], cancellationToken);
            if (query is null) return CommandResult.Format("参数错误", Topic, detail: Usage);

            string output = await query.ConfigureAwait(false);
            return CommandResult.Format("成功", Topic, standardOutput: output);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CommandResult.Format("请求超时", Topic, detail: client.RequestPath);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or FormatException)
        {
            return CommandResult.Format("查询失败", Topic, detail: $"GitHub GET {client.RequestPath}：{error.Message}");
        }
    }

    private static Task<string>? QueryAsync(GitHubClient client, ReadOnlySpan<string> args, CancellationToken cancellationToken)
    {
        if (args is not ["issue" or "pr", _, ..]) return null;
        string kind = args[0];
        string action = args[1];
        args = args[2..];

        string? repository = null;
        string? target = null;
        string state = "open";
        string search = string.Empty;
        int limit = 30;
        bool comments = false;
        bool patch = false;
        for (int i = 0; i < args.Length; i++)
        {
            bool hasValue = i + 1 < args.Length;
            switch (args[i])
            {
                case "-R" or "--repo" when hasValue:
                    repository = args[++i];
                    break;
                case "--state" or "-s" when action == "list" && hasValue:
                    state = args[++i];
                    break;
                case "--search" or "-S" when action == "list" && hasValue:
                    search = args[++i];
                    break;
                case "--limit" or "-L" when action == "list" && hasValue:
                    if (!int.TryParse(args[++i], out limit) || limit is < 1 or > 100) return null;
                    break;
                case "--comments" or "-c" when action == "view":
                    comments = true;
                    break;
                case "--patch" when action == "diff":
                    patch = true;
                    break;
                case string item when target is null && action != "list":
                    target = item;
                    break;
                default:
                    return null;
            }
        }

        if (Uri.TryCreate(target, UriKind.Absolute, out var url) && url.Host == "github.com" &&
            url.AbsolutePath.Trim('/').Split('/') is [var owner, var name, var resource, var id] &&
            resource == (kind == "pr" ? "pull" : "issues"))
        {
            repository = $"{owner}/{name}";
            target = id;
        }

        if (repository is null || !IsRepository(repository)) return null;
        if (action == "list")
        {
            if (state is not ("open" or "closed" or "all") && !(kind == "pr" && state == "merged")) return null;
            return client.ListAsync(repository, kind, state, search, limit, cancellationToken);
        }

        if (!int.TryParse(target, out int number) || number <= 0) return null;
        return action switch
        {
            "view" => client.ViewAsync(repository, kind, number, comments, cancellationToken),
            "diff" when kind == "pr" => client.DiffAsync(repository, number, patch, cancellationToken),
            _ => null,
        };
    }
}
