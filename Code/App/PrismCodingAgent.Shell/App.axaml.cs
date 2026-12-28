using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _ = InitializeMainWindowAsync(desktop);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private async Task InitializeMainWindowAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        MainViewModel? model = null;
        CodingChatRoomPaths paths = CodingChatRoomPaths.CreateForCurrentUser();
        try
        {
            paths = CodingChatStartupOptions.FromArguments(desktop.Args).Paths;
            model = await ShellStartup.InitializeAsync(paths, new AvaloniaMainThreadDispatcher());
            ProcessLogger = model.Application.ProcessLogger;
            var window = new MainWindow { DataContext = model };
            _mcpHost = await ShellStartup.StartMcpAsync(model, ProcessLogger);
            desktop.MainWindow = window;
            window.Show();
        }
        catch (Exception exception)
        {
            await ReportStartupFailureAsync(paths, model, exception);
            var window = new StartupFailureWindow
            {
                DataContext = new StartupFailureViewModel(paths.ConfigurationFile.FullName, exception,
                    () => desktop.TryShutdown(1)),
            };
            desktop.MainWindow = window;
            window.Show();
        }
    }

    internal static Task DisposeStartupStateAsync(MainViewModel? mainViewModel,
        IReadOnlyList<WorkTaskItemViewModel> tasks, IReadOnlyList<CodingWorkTaskRuntime> runtimes)
        => ShellStartup.DisposeStartupStateAsync(mainViewModel, tasks, runtimes);
}
