using System.Net;
using System.Net.Sockets;

namespace OrderFlow.IntegrationTests;

internal static class FreePort
{
    /// <summary>
    /// Finds a port to bind explicitly: one picked by Docker would change when the container restarts.
    /// </summary>
    public static int Find()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
