using System.Net;
using System.Net.Sockets;

namespace OrderFlow.IntegrationTests;

/// <summary>Accepts TCP connections and never answers, like a host that hangs.</summary>
internal sealed class SilentServer : IDisposable
{
    // Pending connections complete the TCP handshake in the backlog, so no accept loop is needed.
    private readonly TcpListener _listener = new(IPAddress.Loopback, port: 0);

    public SilentServer() => _listener.Start();

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Dispose() => _listener.Dispose();
}
