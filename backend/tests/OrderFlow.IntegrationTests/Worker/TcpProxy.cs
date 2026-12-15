using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace OrderFlow.IntegrationTests.Worker;

/// <summary>
/// Stands between one worker and a server it depends on. Cutting it is, for both sides, the same as the worker's
/// machine or network going down: nothing is closed politely and nothing can connect again.
/// </summary>
internal sealed class TcpProxy : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, port: 0);
    private readonly ConcurrentDictionary<TcpClient, bool> _clients = new();
    private readonly int _targetPort;
    private volatile bool _isCut;
    private int _accepted;

    public TcpProxy(int targetPort)
    {
        _targetPort = targetPort;
        _listener.Start();
        _ = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>How many connections were opened so far.</summary>
    public int Accepted => Volatile.Read(ref _accepted);

    public void Cut()
    {
        _isCut = true;
        DropConnections();
    }

    public void Restore() => _isCut = false;

    /// <summary>Closes the current connections, but accepts new ones.</summary>
    public void DropConnections()
    {
        foreach (var client in _clients.Keys)
        {
            Reset(client);
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        Cut();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                Interlocked.Increment(ref _accepted);
                _ = ForwardAsync(client);
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // The proxy was disposed.
        }
    }

    private async Task ForwardAsync(TcpClient source)
    {
        var target = new TcpClient();
        _clients[source] = true;
        _clients[target] = true;
        try
        {
            if (!_isCut)
            {
                await target.ConnectAsync(IPAddress.Loopback, _targetPort);
                await Task.WhenAny(CopyAsync(source, target), CopyAsync(target, source));
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // Either side went away.
        }
        finally
        {
            Reset(source);
            Reset(target);
        }
    }

    private static async Task CopyAsync(TcpClient from, TcpClient to)
    {
        try
        {
            await from.GetStream().CopyToAsync(to.GetStream());
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // Either side went away.
        }
    }

    private void Reset(TcpClient client)
    {
        _clients.TryRemove(client, out _);
        client.Close();
    }
}
