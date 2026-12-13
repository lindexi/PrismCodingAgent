using System;
using System.Text.Json.Serialization;

namespace PrismCodingAgent.CodingShell.Infrastructure;

internal sealed record McpWorkTask(Guid Id, string DisplayName, bool IsArchived, string? WorkspacePath,
    string? Model, string? ReasoningEffort, McpWorkTaskState? State);

internal sealed record McpWorkTaskState(Guid SessionId, bool IsRunActive, bool IsCompressionActive, bool IsFinalizing);
internal sealed record McpWorkTaskList(McpWorkTask[] Tasks);
internal sealed record McpModelList(string[] Models);
internal sealed record McpSessionMessages(Guid SessionId, McpSessionMessage[] Messages);
internal sealed record McpSessionMessage(string Role, string Text);
internal sealed record McpImage(string MimeType, string Base64);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(McpWorkTask))]
[JsonSerializable(typeof(McpWorkTaskList))]
[JsonSerializable(typeof(McpModelList))]
[JsonSerializable(typeof(McpSessionMessages))]
[JsonSerializable(typeof(McpImage[]))]
internal sealed partial class ShellMcpJsonContext : JsonSerializerContext;
