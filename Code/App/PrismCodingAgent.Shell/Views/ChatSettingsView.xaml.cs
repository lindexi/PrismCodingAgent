using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Views;

/// <summary>显示当前聊天的运行设置与服务操作。</summary>
public partial class ChatSettingsView : UserControl
{
    private string? _logFile;
    private string? _sessionsDirectory;

    /// <summary>初始化聊天设置视图。</summary>
    public ChatSettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshDiagnostics();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) ChatUsage.Close();
            else if (IsLoaded) RefreshDiagnostics();
        };
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ChatViewModel previous)
            {
                PropertyChangedEventManager.RemoveHandler(previous, OnSessionChanged, nameof(ChatViewModel.CurrentSessionId));
                ChatUsage.Close();
            }
            if (e.NewValue is ChatViewModel current)
            {
                PropertyChangedEventManager.AddHandler(current, OnSessionChanged, nameof(ChatViewModel.CurrentSessionId));
            }
        };
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e) => ChatUsage.Close();

    private void RefreshDiagnostics()
    {
        ProcessIdText.Text = Environment.ProcessId.ToString();
        DiagnosticsFeedback.Visibility = Visibility.Collapsed;
        var runtime = (Window.GetWindow(this)?.DataContext as MainViewModel)?.ActiveWorkTask.Runtime;
        _sessionsDirectory = null;
        _logFile = null;
        if (runtime is not null)
        {
            var session = runtime.ChatManager.SelectedSession;
            _sessionsDirectory = runtime.Paths.GetSessionArchiveDirectory(session);
            try
            {
                _logFile = runtime.Paths.FindSessionLogFile(session.SessionId);
            }
            catch (IOException)
            {
                ShowFeedback(Lang.Current.Chat.Diagnostics.PathOpenFailed);
            }
            catch (UnauthorizedAccessException)
            {
                ShowFeedback(Lang.Current.Chat.Diagnostics.PathOpenFailed);
            }
        }
        LogFileInput.Text = _logFile ?? string.Empty;
        LogFileInput.ToolTip = _logFile;
        OpenLogFileButton.IsEnabled = OpenLogFolderButton.IsEnabled = _logFile is not null;
        SessionsDirectoryInput.Text = _sessionsDirectory ?? string.Empty;
        SessionsDirectoryInput.ToolTip = _sessionsDirectory;
        OpenSessionsButton.IsEnabled = _sessionsDirectory is not null;

        ProcessLogFileInput.Text = string.Empty;
        ProcessLogFileInput.ToolTip = null;
        OpenProcessLogFileButton.IsEnabled = OpenProcessLogFolderButton.IsEnabled = false;
        _ = RefreshDiagnosticsAsync();

        async Task RefreshDiagnosticsAsync()
        {
            var processLogger = (Application.Current as App)?.ProcessLogger;
            try
            {
                if (processLogger is ILogFilePathProvider provider)
                {
                    string? processLogPath = await provider.GetLogFilePathAsync();
                    ProcessLogFileInput.Text = processLogPath ?? string.Empty;
                    ProcessLogFileInput.ToolTip = processLogPath;
                    OpenProcessLogFileButton.IsEnabled = OpenProcessLogFolderButton.IsEnabled = !string.IsNullOrWhiteSpace(processLogPath);
                }
            }
            catch (Exception exception)
            {
                ShowFeedback(Lang.Current.Chat.Diagnostics.PathOpenFailed);
                _ = processLogger.TryLogDiagnosticAsync("[ChatSettingsView][RefreshDiagnostics]", "读取进程日志路径失败。", exception);
            }
        }
    }

    private void CopyPidClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Environment.ProcessId.ToString());
            DiagnosticsFeedback.Visibility = Visibility.Collapsed;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowFeedback(Lang.Current.Chat.Diagnostics.CopyFailed);
        }
    }

    private void LaunchDebuggerClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Debugger.Launch();
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException or System.Security.SecurityException)
        {
            ShowFeedback(Lang.Current.Chat.Diagnostics.DebuggerFailed);
        }
    }

    private void OpenLogClicked(object sender, RoutedEventArgs e) => OpenPath(_logFile);
    private void OpenLogFolderClicked(object sender, RoutedEventArgs e) => OpenPath(Path.GetDirectoryName(_logFile));
    private void OpenProcessLogClicked(object sender, RoutedEventArgs e) => OpenPath(ProcessLogFileInput.Text);
    private void OpenProcessLogFolderClicked(object sender, RoutedEventArgs e) => OpenPath(Path.GetDirectoryName(ProcessLogFileInput.Text));
    private void OpenSessionsClicked(object sender, RoutedEventArgs e) => OpenPath(_sessionsDirectory);

    private void OpenPath(string? path)
    {
        if (path is null) return;
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            DiagnosticsFeedback.Visibility = Visibility.Collapsed;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            ShowFeedback(Lang.Current.Chat.Diagnostics.PathOpenFailed);
        }
    }

    private void ShowFeedback(string message)
    {
        DiagnosticsFeedback.Text = message;
        DiagnosticsFeedback.Visibility = Visibility.Visible;
    }
}
