using System.ComponentModel;
using System.Diagnostics;

namespace PrismCodingAgent.CodingShell.Services;

internal static class LanguageServerInstallCommand
{
    internal static void Install()
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { "tool", "update", "-g", ToolName, PrereleaseArgument },
        };
        try
        {
            using var process = Process.Start(startInfo);
        }
        catch (Win32Exception exception)
        {
            ((DesktopApplication.Current as App)?.ProcessLogger).LogDiagnostic("[LanguageServerInstallCommand]", $"启动 LSP 安装失败。Command={Text}", exception);
        }
    }

    internal const string ToolName = "roslyn-language-server";
    internal const string PrereleaseArgument = "--prerelease";
    internal const string Text = "dotnet tool update -g " + ToolName + " " + PrereleaseArgument;
}
