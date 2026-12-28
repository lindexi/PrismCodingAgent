#if USE_AVALONIA
global using DesktopApplication = Avalonia.Application;
#elif USE_WPF
global using DesktopApplication = System.Windows.Application;
#endif

global using AgentLib.Logging;

using System;
using System.Threading.Tasks;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell;

public partial class App
{
    private ShellMcpHost? _mcpHost;
    internal ISessionCopilotChatLogger? ProcessLogger { get; private set; }

    internal static async Task PrepareExitAsync(MainViewModel? model)
    {
        var app = Current as App;
        if (app?._mcpHost is { } host)
        {
            app._mcpHost = null;
            try { await host.StopAsync(); }
            catch (Exception error)
            {
                await app.ProcessLogger.TryLogDiagnosticAsync("[App][Shutdown]", "MCP 停止失败，继续退出。", error);
            }
        }
        if (model is null) return;
        try { await model.DisposeAsync(); }
        catch (Exception error)
        {
            await (app?.ProcessLogger).TryLogDiagnosticAsync("[App][Shutdown]", "释放应用资源失败，继续退出。", error);
        }
    }

    private async Task ReportStartupFailureAsync(CodingChatRoomPaths paths, MainViewModel? model, Exception error)
    {
        if (model is not null) await PrepareExitAsync(model);
        try
        {
            ProcessLogger = model?.Application.ProcessLogger
                ?? new FileCopilotChatLogger(paths.LogDirectory).CreateSessionLogger($"Main_{Environment.ProcessId}");
            await ProcessLogger.TryLogDiagnosticAsync("[App][Startup]",
                $"Main ProcessId={Environment.ProcessId}；应用初始化失败。RootDirectory={paths.RootDirectory}", error);
        }
        catch (Exception loggingError)
        {
            System.Diagnostics.Trace.TraceError("[App][Startup] StartupError={0}; LoggingError={1}", error, loggingError);
        }
    }
}
