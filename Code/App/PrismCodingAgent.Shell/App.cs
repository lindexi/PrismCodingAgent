#if USE_AVALONIA
global using DesktopApplication = Avalonia.Application;
#elif USE_WPF
global using DesktopApplication = System.Windows.Application;
#endif

global using AgentLib.Logging;

using System;
using System.Threading.Tasks;
using AgentLib;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Applications;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell;

public partial class App
{
    private CodingAgentApplication? _application;
    private MainViewModel? _mainViewModel;
    private ShellMcpHost? _mcpHost;

    internal ISessionCopilotChatLogger? ProcessLogger { get; private set; }

    private async Task<MainWindow> CreateMainWindowAsync(CodingChatRoomPaths paths, IMainThreadDispatcher dispatcher)
    {
        _mainViewModel = await ShellStartup.InitializeAsync(paths, dispatcher);
        _application = _mainViewModel.Application;
        ProcessLogger = _application.ProcessLogger;
        var window = new MainWindow { DataContext = _mainViewModel };
        _mcpHost = await ShellStartup.StartMcpAsync(_mainViewModel, ProcessLogger);
        return window;
    }

    private async Task ReportStartupFailureAsync(CodingChatRoomPaths paths, Exception error)
    {
        try
        {
            ProcessLogger = _application?.Paths == paths ? _application.ProcessLogger
                : new FileCopilotChatLogger(paths.LogDirectory).CreateSessionLogger($"Main_{Environment.ProcessId}");
            await ProcessLogger.TryLogDiagnosticAsync("[App][Startup]",
                $"Main ProcessId={Environment.ProcessId}；应用初始化失败。RootDirectory={paths.RootDirectory}", error);
        }
        catch (Exception loggingError)
        {
            System.Diagnostics.Trace.TraceError("[App][Startup] StartupError={0}; LoggingError={1}", error, loggingError);
        }
    }

    internal async Task PrepareExitAsync()
    {
        try
        {
            if (_mcpHost is not null) await _mcpHost.StopAsync();
        }
        catch (Exception error)
        {
            await ProcessLogger.TryLogDiagnosticAsync("[App][Shutdown]", "MCP 停止失败，继续退出。", error);
        }

        try
        {
            if (_mainViewModel is not null) await _mainViewModel.DisposeAsync();
        }
        catch (Exception error)
        {
            await ProcessLogger.TryLogDiagnosticAsync("[App][Shutdown]", "释放界面资源失败，继续退出。", error);
        }

        try
        {
            if (_application is not null) await _application.DisposeAsync();
        }
        catch (Exception error)
        {
            await ProcessLogger.TryLogDiagnosticAsync("[App][Shutdown]", "释放工作项失败，继续退出。", error);
        }
    }
}
