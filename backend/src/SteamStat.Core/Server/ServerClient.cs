using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SteamStat.Core.Sync;

namespace SteamStat.Core.Server;

public enum ServerApiErrorKind
{
    /// <summary>令牌无效或已被吊销（需要重新配对）。</summary>
    Unauthorized,
    /// <summary>网络不可达、超时或服务端 5xx。</summary>
    Network,
    /// <summary>不是 Steam Stat 服务端，或协议版本不兼容。</summary>
    Incompatible,
    /// <summary>请求被拒绝（参数不对、配对码无效、对象不允许写）。</summary>
    Rejected,
    /// <summary>服务端返回了无法理解的响应。</summary>
    Protocol
}

public sealed class ServerApiException(ServerApiErrorKind kind, string message, Exception? innerException = null, string? code = null)
    : Exception(message, innerException)
{
    public ServerApiErrorKind Kind { get; } = kind;

    /// <summary>服务端给的错误码（{"error":"code"}），没有时为 null。</summary>
    public string? Code { get; } = code;
}

/// <summary>
/// 自建服务端的 HTTP 客户端。HttpClient 由调用方提供（走用户配置的代理，超时在那里设）。
/// 令牌只放在 Authorization 头里，不进日志、不进查询串。
/// </summary>
public sealed class SteamStatServerClient
{
    private const int MaxErrorBody = 4096;
    private readonly HttpClient _http;
    private readonly Uri _baseUri;
    private readonly string? _token;

    public SteamStatServerClient(HttpClient http, Uri baseUri, string? token)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
        _baseUri = ServerProtocol.NormalizeBaseUri(baseUri.ToString())
                   ?? throw new ServerApiException(ServerApiErrorKind.Rejected, "The server address must be https (http is only allowed on the local network).");
        _token = token;
    }

    public Uri BaseUri => _baseUri;

    public Uri Endpoint(string relative) => new(_baseUri, ServerProtocol.ApiPrefix.TrimStart('/') + "/" + relative.TrimStart('/'));

    public Uri WebSocketEndpoint()
    {
        var builder = new UriBuilder(Endpoint("ws")) { Scheme = _baseUri.Scheme == "https" ? "wss" : "ws" };
        builder.Port = _baseUri.IsDefaultPort ? -1 : _baseUri.Port;
        return builder.Uri;
    }

    public async Task<ServerHealthDto> GetHealthAsync(CancellationToken cancellationToken = default)
    {
        var health = await SendAsync<ServerHealthDto>(HttpMethod.Get, "health", null, authorize: false, cancellationToken).ConfigureAwait(false);
        if (health?.Product != ServerProtocol.Product) throw new ServerApiException(ServerApiErrorKind.Incompatible, "This address is not a Steam Stat server.");
        if (health.Protocol != ServerProtocol.Version) throw new ServerApiException(ServerApiErrorKind.Incompatible, $"Unsupported server protocol {health.Protocol}.");
        return health;
    }

    public async Task<ServerPairResponse> PairAsync(ServerPairRequest request, CancellationToken cancellationToken = default)
        => await SendAsync<ServerPairResponse>(HttpMethod.Post, "pair", request, authorize: false, cancellationToken).ConfigureAwait(false)
           ?? throw new ServerApiException(ServerApiErrorKind.Protocol, "Empty pairing response.");

    public async Task<ServerStatusDto> GetStatusAsync(CancellationToken cancellationToken = default)
        => await SendAsync<ServerStatusDto>(HttpMethod.Get, "status", null, true, cancellationToken).ConfigureAwait(false)
           ?? throw new ServerApiException(ServerApiErrorKind.Protocol, "Empty status response.");

    public async Task<ServerPairingCodeDto> CreatePairingCodeAsync(CancellationToken cancellationToken = default)
        => await SendAsync<ServerPairingCodeDto>(HttpMethod.Post, "pairing-codes", null, true, cancellationToken).ConfigureAwait(false)
           ?? throw new ServerApiException(ServerApiErrorKind.Protocol, "Empty pairing code response.");

    public Task UnpairAsync(string deviceId, CancellationToken cancellationToken = default)
        => SendAsync<object>(HttpMethod.Delete, $"devices/{Uri.EscapeDataString(deviceId)}", null, true, cancellationToken);

    public async Task<ServerLoginResultDto> StartLoginAsync(ServerLoginStartRequest request, CancellationToken cancellationToken = default)
        => await SendAsync<ServerLoginResultDto>(HttpMethod.Post, "steam/login", request, true, cancellationToken).ConfigureAwait(false)
           ?? new ServerLoginResultDto();

    public Task SendLoginInputAsync(ServerLoginInputRequest request, CancellationToken cancellationToken = default)
        => SendAsync<object>(HttpMethod.Post, "steam/login/input", request, true, cancellationToken);

    public Task UpdateAccountAsync(string accountName, ServerAccountUpdateRequest request, CancellationToken cancellationToken = default)
        => SendAsync<object>(HttpMethod.Put, $"steam/accounts/{Uri.EscapeDataString(accountName)}", request, true, cancellationToken);

    public Task RemoveAccountAsync(string accountName, CancellationToken cancellationToken = default)
        => SendAsync<object>(HttpMethod.Delete, $"steam/accounts/{Uri.EscapeDataString(accountName)}", null, true, cancellationToken);

    public async Task<ServerSyncJoinResponse> JoinSyncAsync(ServerSyncJoinRequest request, CancellationToken cancellationToken = default)
        => await SendAsync<ServerSyncJoinResponse>(HttpMethod.Post, "sync/join", request, true, cancellationToken).ConfigureAwait(false)
           ?? new ServerSyncJoinResponse();

    public Task LeaveSyncAsync(CancellationToken cancellationToken = default)
        => SendAsync<object>(HttpMethod.Post, "sync/leave", null, true, cancellationToken);

    public async Task<IReadOnlyList<ServerLogLineDto>> GetLogsAsync(int limit, CancellationToken cancellationToken = default)
        => await SendAsync<List<ServerLogLineDto>>(HttpMethod.Get, $"logs?limit={Math.Clamp(limit, 1, 2000)}", null, true, cancellationToken).ConfigureAwait(false)
           ?? [];

    #region 同步对象

    public async Task<IReadOnlyList<SyncObjectInfo>> ListObjectsAsync(string prefix, CancellationToken cancellationToken = default)
        => await SendAsync<List<SyncObjectInfo>>(HttpMethod.Get, $"sync/objects?prefix={Uri.EscapeDataString(prefix)}", null, true, cancellationToken).ConfigureAwait(false)
           ?? [];

    public async Task<byte[]?> GetObjectAsync(string key, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, ObjectPath(key), true);
        using var response = await SendRawAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task PutObjectAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Put, ObjectPath(key), true);
        request.Content = new ReadOnlyMemoryContent(content);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await SendRawAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> TryCreateObjectAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Put, ObjectPath(key), true);
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        request.Content = new ReadOnlyMemoryContent(content);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await SendRawAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed) return false;
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task DeleteObjectAsync(string key, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Delete, ObjectPath(key), true);
        using var response = await SendRawAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return;
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static string ObjectPath(string key)
    {
        SyncKeys.Validate(key);
        return "sync/objects/" + string.Join('/', key.Split('/').Select(Uri.EscapeDataString));
    }

    #endregion

    #region 实时通道

    /// <summary>
    /// 连接实时通道并逐条交给 <paramref name="onEvent"/>，直到断开或取消。断线重连由调用方负责。
    /// </summary>
    public async Task ListenAsync(Func<ServerEvent, Task> onEvent, IWebProxy? proxy, CancellationToken cancellationToken)
    {
        using var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(25);
        if (proxy != null) socket.Options.Proxy = proxy;
        if (_token != null) socket.Options.SetRequestHeader("Authorization", $"Bearer {_token}");
        try
        {
            await socket.ConnectAsync(WebSocketEndpoint(), cancellationToken).ConfigureAwait(false);
        }
        catch (WebSocketException exception)
        {
            throw new ServerApiException(
                exception.Message.Contains("401", StringComparison.Ordinal) ? ServerApiErrorKind.Unauthorized : ServerApiErrorKind.Network,
                "Could not open the realtime channel.", exception);
        }

        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch (WebSocketException exception)
            {
                throw new ServerApiException(ServerApiErrorKind.Network, "The realtime channel was interrupted.", exception);
            }
            if (result.MessageType == WebSocketMessageType.Close)
            {
                if (result.CloseStatus == WebSocketCloseStatus.PolicyViolation)
                    throw new ServerApiException(ServerApiErrorKind.Unauthorized, "The server closed the realtime channel.");
                return;
            }
            message.Write(buffer, 0, result.Count);
            if (message.Length > ServerEventLimits.MaxMessageBytes)
                throw new ServerApiException(ServerApiErrorKind.Protocol, "A realtime message is too large.");
            if (!result.EndOfMessage) continue;
            ServerEvent? serverEvent;
            try
            {
                serverEvent = JsonSerializer.Deserialize<ServerEvent>(message.GetBuffer().AsSpan(0, (int)message.Length), ServerProtocol.Json);
            }
            catch (JsonException exception)
            {
                throw new ServerApiException(ServerApiErrorKind.Protocol, "A realtime message could not be read.", exception);
            }
            message.SetLength(0);
            if (serverEvent != null) await onEvent(serverEvent).ConfigureAwait(false);
        }
    }

    #endregion

    private HttpRequestMessage CreateRequest(HttpMethod method, string relative, bool authorize)
    {
        var request = new HttpRequestMessage(method, Endpoint(relative));
        if (authorize)
        {
            if (_token == null) throw new ServerApiException(ServerApiErrorKind.Unauthorized, "This device is not paired with the server.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        }
        return request;
    }

    private async Task<T?> SendAsync<T>(HttpMethod method, string relative, object? body, bool authorize, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(method, relative, authorize);
        if (body != null) request.Content = JsonContent.Create(body, body.GetType(), options: ServerProtocol.Json);
        using var response = await SendRawAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        if (typeof(T) == typeof(object) || response.StatusCode == HttpStatusCode.NoContent) return default;
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ServerProtocol.Json, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new ServerApiException(ServerApiErrorKind.Protocol, "The server returned an unreadable response.", exception);
        }
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new ServerApiException(ServerApiErrorKind.Network, "The server could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServerApiException(ServerApiErrorKind.Network, "The server did not answer in time.", exception);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        var status = (int)response.StatusCode;
        var body = string.Empty;
        try
        {
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            body = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, MaxErrorBody));
        }
        catch (HttpRequestException)
        {
        }
        var kind = status switch
        {
            401 or 403 => ServerApiErrorKind.Unauthorized,
            400 or 404 or 409 or 413 or 422 or 429 => ServerApiErrorKind.Rejected,
            426 => ServerApiErrorKind.Incompatible,
            >= 500 => ServerApiErrorKind.Network,
            _ => ServerApiErrorKind.Protocol
        };
        var code = body.Length > 0 ? ServerErrorBody.Code(body) : null;
        throw new ServerApiException(kind, $"The server answered {status} ({code ?? "no body"}).", code: code);
    }
}

public static class ServerEventLimits
{
    /// <summary>一条实时消息的上限（好友快照几百个好友也不到 1 MB）。</summary>
    public const int MaxMessageBytes = 4 * 1024 * 1024;
}

/// <summary>服务端错误响应体：{"error":"code"}。只取错误码，不把任意文本带进异常。</summary>
public static class ServerErrorBody
{
    public static string Code(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.String
                && error.GetString() is { Length: > 0 and <= 64 } code
                && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
                return code;
        }
        catch (JsonException)
        {
        }
        return "error";
    }
}

/// <summary>把服务端的同步对象接口包装成 <see cref="ISyncStorage"/>：桌面端选「自建服务端」作为同步存储时使用。</summary>
public sealed class ServerSyncStorage(SteamStatServerClient client) : ISyncStorage
{
    public Task<IReadOnlyList<SyncObjectInfo>> ListAsync(string prefix, CancellationToken cancellationToken = default)
    {
        SyncKeys.ValidatePrefix(prefix);
        return Wrap(() => client.ListObjectsAsync(prefix, cancellationToken));
    }

    public Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default)
        => Wrap(() => client.GetObjectAsync(key, cancellationToken));

    public Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
        => Wrap(async () =>
        {
            await client.PutObjectAsync(key, content, cancellationToken).ConfigureAwait(false);
            return true;
        });

    public Task<bool> TryCreateAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
        => Wrap(() => client.TryCreateObjectAsync(key, content, cancellationToken));

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        => Wrap(async () =>
        {
            await client.DeleteObjectAsync(key, cancellationToken).ConfigureAwait(false);
            return true;
        });

    private static async Task<T> Wrap<T>(Func<Task<T>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (ServerApiException exception)
        {
            throw new SyncStorageException(exception.Kind switch
            {
                ServerApiErrorKind.Unauthorized => SyncStorageErrorKind.Unauthorized,
                ServerApiErrorKind.Network => SyncStorageErrorKind.Network,
                ServerApiErrorKind.Rejected => SyncStorageErrorKind.Configuration,
                _ => SyncStorageErrorKind.Protocol
            }, exception.Message, exception);
        }
    }
}
