using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using PrismCodingAgent.CodingShell.Exceptions;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Localizations;

namespace PrismCodingAgent.CodingShell.Services.Settings;

internal sealed class CodingChatSettingsService
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    internal const string ConfigurationFilePathKey = "PrismCodingAgent.ConfigurationFilePath";

    private readonly CodingChatRoomPaths _paths;

    internal AgentApiManagerConfiguration AppliedModelConfiguration { get; private set; } = new();
    internal PrismCodingAgentShellSettings AppliedShellSettings { get; private set; } = new()
    {
        LanguageTag = ShellLanguage.GetDefault(),
    };

    public CodingChatSettingsService(CodingChatRoomPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
    }

    public async Task<CodingChatSettingsSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        _paths.EnsureDirectories();

        PrismCodingAgentShellSettings shellSettings = await LoadInitialShellSettingsAsync(cancellationToken).ConfigureAwait(false);
        AgentApiManagerConfiguration? modelConfiguration = null;
        JsonException? modelConfigurationError = null;

        _paths.ConfigurationFile.Refresh();
        if (_paths.ConfigurationFile.Exists)
        {
            try
            {
                modelConfiguration = await AgentApiManagerConfiguration
                    .FromJsonFileAsync(_paths.ConfigurationFile)
                    .ConfigureAwait(false);
            }
            catch (JsonException exception)
            {
                exception.Data[ConfigurationFilePathKey] = _paths.ConfigurationFile.FullName;
                modelConfigurationError = exception;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                exception.Data[ConfigurationFilePathKey] = _paths.ConfigurationFile.FullName;
                throw;
            }
        }

        return new CodingChatSettingsSnapshot(modelConfiguration, shellSettings, modelConfigurationError);
    }

    public async Task SaveAsync
    (
        AgentApiManagerConfiguration modelConfiguration,
        PrismCodingAgentShellSettings shellSettings,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(modelConfiguration);
        ArgumentNullException.ThrowIfNull(shellSettings);
        cancellationToken.ThrowIfCancellationRequested();

        _paths.EnsureDirectories();
        shellSettings = shellSettings with { LanguageTag = ShellLanguage.Normalize(shellSettings.LanguageTag) };
        string shellJson = JsonSerializer.Serialize(shellSettings, s_jsonOptions);
        await modelConfiguration.SaveToFileAsync(_paths.ConfigurationFile);
        try { await File.WriteAllTextAsync(_paths.ShellSettingsFile.FullName, shellJson, cancellationToken); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new ShellSettingsWriteException(_paths.ShellSettingsFile.FullName, error);
        }

        ApplyShellSettings(modelConfiguration, shellSettings);
    }

    internal void ApplyShellSettings(
        AgentApiManagerConfiguration modelConfiguration,
        PrismCodingAgentShellSettings shellSettings)
    {
        AppliedModelConfiguration = modelConfiguration;
        string? apiKey = DeepSeekApiKeyResolver.Resolve(shellSettings.DeepSeekApiKey, modelConfiguration);
        AppliedShellSettings = apiKey == shellSettings.DeepSeekApiKey
            ? shellSettings
            : shellSettings with { DeepSeekApiKey = apiKey };
    }

    internal async Task<PrismCodingAgentShellSettings> LoadInitialShellSettingsAsync(CancellationToken cancellationToken = default)
    {
        _paths.ShellSettingsFile.Refresh();
        return _paths.ShellSettingsFile.Exists
            ? await LoadShellSettingsAsync(cancellationToken).ConfigureAwait(false)
            : new PrismCodingAgentShellSettings { IsWindowsSandboxEnabled = false, LanguageTag = ShellLanguage.GetDefault() };
    }

    public async Task<PrismCodingAgentShellSettings> LoadShellSettingsAsync(CancellationToken cancellationToken = default)
    {
        _paths.ShellSettingsFile.Refresh();
        if (!_paths.ShellSettingsFile.Exists)
        {
            return new PrismCodingAgentShellSettings { LanguageTag = ShellLanguage.GetDefault() };
        }

        PrismCodingAgentShellSettings settings;
        try
        {
            string json = await File.ReadAllTextAsync(_paths.ShellSettingsFile.FullName, cancellationToken).ConfigureAwait(false);
            settings = JsonSerializer.Deserialize<PrismCodingAgentShellSettings>(json, s_jsonOptions) ?? new();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            exception.Data[ConfigurationFilePathKey] = _paths.ShellSettingsFile.FullName;
            throw;
        }
        return settings with
        {
            LanguageTag = settings.LanguageTag is { } languageTag
                ? ShellLanguage.Normalize(languageTag)
                : ShellLanguage.GetDefault(),
        };
    }
}

internal sealed record CodingChatSettingsSnapshot
(
    AgentApiManagerConfiguration? ModelConfiguration,
    PrismCodingAgentShellSettings ShellSettings,
    JsonException? ModelConfigurationError
);
