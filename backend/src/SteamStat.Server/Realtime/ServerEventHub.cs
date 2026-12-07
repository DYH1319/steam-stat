using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using SteamStat.Core.Server;

namespace SteamStat.Server.Realtime;

/// <summary>
/// 实时通道：每个已配对设备可以开一条 WebSocket，服务端只往下推（客户端发来的内容只用来保活）。
/// 每条连接有自己的有界队列，慢的客户端只会丢掉自己的旧消息，不会拖住别人。
/// </summary>
internal sealed class ServerEventHub(TimeProvider timeProvider, ILogger<ServerEventHub> logger)
{
    private const int QueueCapacity = 256;
    private readonly ConcurrentDictionary<long, Connection> _connections = new();
    private long _nextId;

    public int ConnectionCount => _connections.Count;

    public bool IsOnline(string deviceId) => _connections.Values.Any(connection => connection.DeviceId == deviceId);

    public void Broadcast<T>(string type, T payload, string? exceptDeviceId = null)
    {
        var message = JsonSerializer.SerializeToUtf8Bytes(
            ServerEvent.Create(type, payload, timeProvider.GetUtcNow().ToUnixTimeSeconds()), ServerProtocol.Json);
        if (message.Length > ServerEventLimits.MaxMessageBytes)
        {
            logger.LogWarning("Dropped a {EventType} event of {Bytes} bytes", type, message.Length);
            return;
        }
        foreach (var connection in _connections.Values)
        {
            if (exceptDeviceId != null && connection.DeviceId == exceptDeviceId) continue;
            connection.Queue.Writer.TryWrite(message);
        }
    }

    /// <summary>接管一条已经通过鉴权的 WebSocket，直到它断开。</summary>
    public async Task RunAsync(WebSocket socket, string? deviceId, IReadOnlyList<ServerEvent> initial, CancellationToken cancellationToken)
    {
        var connection = new Connection(deviceId, Channel.CreateBounded<byte[]>(new BoundedChannelOptions(QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        }));
        var id = Interlocked.Increment(ref _nextId);
        _connections[id] = connection;
        logger.LogInformation("Realtime channel opened for {DeviceId} ({Connections} open)", deviceId ?? "admin", _connections.Count);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            foreach (var serverEvent in initial)
                connection.Queue.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(serverEvent, ServerProtocol.Json));
            var sending = SendLoopAsync(socket, connection, linked.Token);
            var receiving = ReceiveLoopAsync(socket, linked.Token);
            await Task.WhenAny(sending, receiving).ConfigureAwait(false);
            linked.Cancel();
            try
            {
                await Task.WhenAll(sending, receiving).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
            {
            }
        }
        finally
        {
            _connections.TryRemove(id, out _);
            connection.Queue.Writer.TryComplete();
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
                {
                }
            }
            logger.LogInformation("Realtime channel closed for {DeviceId}", deviceId ?? "admin");
        }
    }

    /// <summary>设备被吊销时断开它的连接。</summary>
    public void Disconnect(string deviceId)
    {
        foreach (var (id, connection) in _connections)
        {
            if (connection.DeviceId != deviceId) continue;
            connection.Queue.Writer.TryComplete();
            _connections.TryRemove(id, out _);
        }
    }

    private static async Task SendLoopAsync(WebSocket socket, Connection connection, CancellationToken cancellationToken)
    {
        await foreach (var message in connection.Queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            await socket.SendAsync(message, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task ReceiveLoopAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024];
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) return;
        }
    }

    private sealed record Connection(string? DeviceId, Channel<byte[]> Queue);
}
