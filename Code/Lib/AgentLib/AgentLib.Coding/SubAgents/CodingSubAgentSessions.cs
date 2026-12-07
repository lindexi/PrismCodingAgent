using System.Collections.Concurrent;
using System.Text.Json;
using AgentLib.Logging;
using AgentLib.Model;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.SubAgents;

internal sealed class CodingSubAgentSessions : ISessionAdditionalInfo
{
    private const string SessionsKey = "AgentLib.Coding.SubAgentSessions";
    private const string ThinkingSessionsKey = "AgentLib.Coding.ThinkingSubAgentSessions";
    private readonly ConcurrentDictionary<string, SessionEntry> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 仅用于序列化会话内容
    /// </summary>
    private readonly ChatClientAgent _serializationAgent;

    private sealed record SessionEntry(string Path, CopilotChatSession? Session = null);

    private CodingSubAgentSessions(IChatClient chatClient)
    {
        _serializationAgent = new ChatClientAgent(chatClient);
    }

    /// <summary>
    /// 准备好的子智能体会话集合，供当前对话使用。准备过程独立于多个子智能体开始执行之前，自然就不存在多个子智能体之间的并发问题
    /// </summary>
    /// <param name="parent"></param>
    /// <param name="chatClient">用于创建仅用于序列化的 <see cref="ChatClientAgent"/> 对象</param>
    /// <returns></returns>
    internal static async Task PrepareAsync(CopilotChatSession parent, IChatClient chatClient)
    {
        await PrepareIndexAsync(parent, chatClient, SessionsKey).ConfigureAwait(false);
        await PrepareIndexAsync(parent, chatClient, ThinkingSessionsKey).ConfigureAwait(false);
    }

    private static async Task PrepareIndexAsync(CopilotChatSession parent, IChatClient chatClient, string indexKey)
    {
        parent.AdditionalInfo.TryGetValue(indexKey, out ISessionAdditionalInfo? value);
        if (value is CodingSubAgentSessions) return;

        var sessions = new CodingSubAgentSessions(chatClient);
        if (value is JsonSessionAdditionalInfo json)
        {
            foreach (JsonProperty item in ReadIndex(json))
            {
                if (ReadPath(item) is { } path)
                {
                    sessions._entries[item.Name] = new SessionEntry(path);
                }
                else
                {
                    await parent.Logger.TryLogDiagnosticAsync("[CodingSubAgentSessions][Restore]",
                        $"忽略非字符串的子代理会话路径。SessionId={parent.SessionId:N}, IndexKey={indexKey}, EntryName={item.Name}, JsonValueKind={item.Value.ValueKind}")
                        .ConfigureAwait(false);
                }
            }
        }
        parent.AdditionalInfo.Set(indexKey, sessions);
    }

    internal static string[] ListNames(CopilotChatSession parent) =>
        ReadNames(parent, SessionsKey).Union(ReadNames(parent, ThinkingSessionsKey), StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();

    private static IEnumerable<string> ReadNames(CopilotChatSession parent, string indexKey)
    {
        parent.AdditionalInfo.TryGetValue(indexKey, out ISessionAdditionalInfo? value);
        return value switch
        {
            CodingSubAgentSessions sessions => sessions._entries.Keys,
            JsonSessionAdditionalInfo json => ReadIndex(json).Where(item => ReadPath(item) is not null).Select(item => item.Name),
            _ => [],
        };
    }

    private static IEnumerable<JsonProperty> ReadIndex(JsonSessionAdditionalInfo json) =>
        json.Value.ValueKind == JsonValueKind.Object ? json.Value.EnumerateObject() : [];

    private static string? ReadPath(JsonProperty item) =>
        item.Value.ValueKind == JsonValueKind.String ? item.Value.GetString() : null;

    internal static Task<CopilotChatSession> GetOrCreateSessionAsync(CopilotChatSession parent,
        string modelPurpose, string? name, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name)) return Task.FromResult(parent.CreateSubSession());

        string indexKey = modelPurpose == CodingModelPurposes.CodeWriting ? SessionsKey : ThinkingSessionsKey;
        var sessions = (CodingSubAgentSessions)parent.AdditionalInfo[indexKey];
        return sessions.GetOrCreateSessionAsync(parent, name, cancellationToken);
    }

    private async Task<CopilotChatSession> GetOrCreateSessionAsync(CopilotChatSession parent,
        string name, CancellationToken cancellationToken)
    {
        _entries.TryGetValue(name, out SessionEntry? entry);
        if (entry?.Session is { } existing) return existing;

        var session = parent.CreateSubSession();
        string path = entry?.Path ?? $"SubAgentSessions/{session.SessionId:N}.json";
        if (entry is not null)
        {
            using Stream stream = parent.AdditionalInfo.Storage.OpenRead(path);
            using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            session.SetAgentSession(await _serializationAgent.DeserializeSessionAsync(document.RootElement,
                cancellationToken: cancellationToken).ConfigureAwait(false));
        }

        _entries[name] = new SessionEntry(path, session);
        return session;
    }

    public async ValueTask<JsonElement> SerializeAsync(ISessionStorage storage, CancellationToken cancellationToken = default)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, entry) in _entries)
        {
            paths.Add(name, entry.Path);
            if (entry.Session?.AgentSession is not { } agentSession) continue;
            JsonElement state = await _serializationAgent.SerializeSessionAsync(agentSession,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            using Stream stream = storage.OpenWrite(entry.Path);
            await JsonSerializer.SerializeAsync(stream, state, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        return JsonSerializer.SerializeToElement(paths);
    }
}
