using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentLib.Coding.Tools.ExecuteCommands.GitHub;

internal sealed class GitHubClient(HttpClient httpClient, string? token)
{
    internal string RequestPath { get; private set; } = string.Empty;

    internal async Task<string> ListAsync(string repository, string kind, string state, string search, int limit,
        CancellationToken cancellationToken)
    {
        string query = $"repo:{repository} is:{kind}";
        if (state != "all") query += $" is:{state}";
        if (!string.IsNullOrWhiteSpace(search)) query += $" {search}";

        string path = $"search/issues?q={Uri.EscapeDataString(query)}&sort=created&order=desc&per_page={limit}";
        var result = await GetAsync<SearchResult>(path, cancellationToken).ConfigureAwait(false);
        var output = new StringBuilder($"共 {result.TotalCount} 条，显示 {result.Items.Length} 条");
        foreach (var item in result.Items)
        {
            output.AppendLine().Append(item.Summary).Append(' ').Append(item.HtmlUrl);
        }
        return output.ToString();
    }

    internal async Task<string> ViewAsync(string repository, string kind, int number, bool comments,
        CancellationToken cancellationToken)
    {
        string resource = kind == "pr" ? "pulls" : "issues";
        var item = await GetAsync<Item>($"repos/{repository}/{resource}/{number}", cancellationToken).ConfigureAwait(false);
        var output = new StringBuilder(item.Summary).AppendLine().AppendLine(item.HtmlUrl);
        if (item.Head is not null && item.Base is not null)
        {
            output.AppendLine($"{item.Head.Label} → {item.Base.Label}  +{item.Additions} -{item.Deletions}");
        }
        output.AppendLine($"讨论评论：{item.Comments}").AppendLine().Append(item.Body);
        if (comments)
        {
            // Issue 和 PR 的讨论区共用同一评论接口。
            for (int page = 1; (page - 1) * 100 < item.Comments; page++)
            {
                string path = $"repos/{repository}/issues/{number}/comments?per_page=100&page={page}";
                var entries = await GetAsync<Comment[]>(path, cancellationToken).ConfigureAwait(false);
                foreach (var entry in entries)
                {
                    output.AppendLine().AppendLine().AppendLine($"@{entry.User?.Login} · {entry.CreatedAt}").Append(entry.Body);
                }
            }
        }
        return output.ToString();
    }

    internal async Task<string> DiffAsync(string repository, int number, bool patch, CancellationToken cancellationToken)
    {
        string mediaType = patch ? "application/vnd.github.patch" : "application/vnd.github.diff";
        using var response = await SendAsync($"repos/{repository}/pulls/{number}", mediaType, cancellationToken)
            .ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(path, "application/vnd.github+json", cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken).ConfigureAwait(false)
            ?? throw new JsonException($"GitHub GET {path} 返回了空数据。");
    }

    private async Task<HttpResponseMessage> SendAsync(string path, string mediaType, CancellationToken cancellationToken)
    {
        RequestPath = path;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/{path}");
        request.Headers.UserAgent.ParseAdd("PrismCodingAgent");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(mediaType));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            string reason = response.ReasonPhrase ?? response.StatusCode.ToString();
            if (response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                var error = await response.Content.ReadFromJsonAsync<ApiError>(cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                reason = error?.Message ?? reason;
            }
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} {reason}", null, response.StatusCode);
        }
    }

    private sealed record SearchResult([property: JsonPropertyName("total_count")] int TotalCount, Item[] Items);
    private sealed record ApiError(string Message);
    private sealed record User(string Login);
    private sealed record Branch(string Label);
    private sealed record Comment(User? User, string Body, [property: JsonPropertyName("created_at")] string CreatedAt);

    private sealed record Item(int Number, string Title, string State, User? User, string? Body, int Comments,
        [property: JsonPropertyName("html_url")] string HtmlUrl, bool Merged, Branch? Head, Branch? Base,
        int Additions, int Deletions)
    {
        internal string Summary => $"#{Number} [{(Merged ? "merged" : State)}] {Title} · @{User?.Login}";
    }
}
