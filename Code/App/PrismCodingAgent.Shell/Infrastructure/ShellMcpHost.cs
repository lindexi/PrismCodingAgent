using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using AgentLib;
using AgentLib.Logging;
using DotNetCampus.ModelContextProtocol.Servers;
using DotNetCampus.ModelContextProtocol.Transports.Http;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.CodingShell.Infrastructure;

internal sealed record McpConnectionInfo(string HttpUrl, string IpcServiceName);

internal sealed class ShellMcpHost(MainViewModel shell, IMainThreadDispatcher dispatcher,
    ISessionCopilotChatLogger? logger)
{
    private const string ServiceName = "PrismCodingAgent";
    private const int PreferredPort = 25993;
    private const string Route = "/mcp";
    private McpServer? _server;

    internal async Task<McpConnectionInfo> StartAsync()
    {
        int port = SelectPort(IPAddress.Loopback);
        _server = new McpServerBuilder(ServiceName, "1.0.0")
            .WithJsonSerializer(ShellMcpJsonContext.Default)
            .WithTools(tools => tools.WithTool(() => new ShellMcpTools(shell, dispatcher, logger)))
            .WithLocalHostHttp(new LocalHostHttpServerTransportOptions
            {
                Port = port,
                EndPoint = Route,
                IsCompatibleWithSse = false,
            })
            .WithDotNetCampusIpc(ServiceName)
            .Build();
        await _server.StartAsync();
        return new McpConnectionInfo($"http://{IPAddress.Loopback}:{port}{Route}", ServiceName);
    }

    internal async Task StopAsync()
    {
        if (_server is not { } server) return;
        _server = null;
        try
        {
            await server.StopAsync();
        }
        finally
        {
            // The SDK stop signal cancels the transports; disposing them also closes the listeners.
            await Task.WhenAll(server.Transports.Select(transport => transport.DisposeAsync().AsTask()));
        }
    }

    private static int SelectPort(IPAddress ip)
    {
        using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Bind(new IPEndPoint(ip, PreferredPort));
            socket.Listen(1);
            return PreferredPort;
        }
        catch (SocketException exception) when (exception.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            using var ephemeral = new Socket(SocketType.Stream, ProtocolType.Tcp);
            ephemeral.Bind(new IPEndPoint(ip, 0));
            ephemeral.Listen(1);
            return ((IPEndPoint)ephemeral.LocalEndPoint!).Port;
        }
    }
}
