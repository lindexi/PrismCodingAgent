using System;
using System.Text.Json;
using System.Windows.Input;
using PrismCodingAgent.CodingShell.Services.Settings;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>
/// 表示启动失败页面的数据和退出操作。
/// </summary>
public sealed class StartupFailureViewModel
{
    internal StartupFailureViewModel(Exception exception, Action exitAction)
        : this(exception.Data[CodingChatSettingsService.ConfigurationFilePathKey] as string ?? string.Empty, exception, exitAction)
    {
    }

    public StartupFailureViewModel(string configurationFilePath, Exception exception, Action exitAction)
    {
        ArgumentNullException.ThrowIfNull(configurationFilePath);
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(exitAction);

        ConfigurationFilePath = configurationFilePath;
        ErrorLocation = configurationFilePath.Length > 0 && exception is JsonException { LineNumber: long line }
            ? $"{configurationFilePath}:{line + 1}"
            : configurationFilePath;
        ErrorMessage = exception.Message;
        ErrorDetails = exception.ToString();
        ExitCommand = new SimpleCommand(exitAction);
    }

    public string ConfigurationFilePath { get; }

    public string ErrorLocation { get; }

    public string ErrorMessage { get; }

    public string ErrorDetails { get; }

    public ICommand ExitCommand { get; }
}
