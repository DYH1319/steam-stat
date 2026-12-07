using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using SteamStat.Core.Events;

namespace SteamStat.Core.Server;

/// <summary>
/// 自建服务端（SteamStat.Server）与桌面端之间的线路格式。两边都引用这里，字段名就是 JSON 契约。
/// 协议版本只在不兼容的改动时加一；新增字段不加版本，旧客户端忽略不认识的字段。
/// </summary>
public static class ServerProtocol
{
    public const string Product = "steam-stat-server";
    public const int Version = 1;
    public const string ApiPrefix = "/api/v1";

    /// <summary>令牌带非十六进制前缀：Electron.NET 桥会改写形如 GUID 的字符串。</summary>
    public const string DeviceTokenPrefix = "ssd_";
    public const string AdminTokenPrefix = "ssa_";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// 服务端地址：https，或者环回 / 局域网地址上的 http（家里的 NAS）。不能带账号密码、查询串和片段。
    /// 返回规范化后的根地址（末尾带「/」），不合法时返回 null。
    /// </summary>
    public static Uri? NormalizeBaseUri(string? value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return null;
        if (uri.Scheme == "http" && !IsPrivateHost(uri.Host)) return null;
        var path = uri.AbsolutePath.EndsWith('/') ? uri.AbsolutePath : uri.AbsolutePath + "/";
        return new UriBuilder(uri) { Path = path }.Uri;
    }

    /// <summary>是否明文连接（只允许环回和局域网）。界面据此提示。</summary>
    public static bool IsInsecure(Uri baseUri) => baseUri.Scheme == "http";

    internal static bool IsPrivateHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".lan", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host.Trim('[', ']'), out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
               || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
               || (bytes[0] == 192 && bytes[1] == 168)
               || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127);
    }
}

public static class ServerEventTypes
{
    /// <summary>连接建立：服务端 ID、本连接对应的设备。</summary>
    public const string Hello = "hello";
    /// <summary>某台设备写了新的同步段，其他设备应尽快拉取。</summary>
    public const string Segment = "segment";
    /// <summary>服务端状态（账号、租约、设备）变化。</summary>
    public const string Status = "status";
    /// <summary>服务端上的 Steam 登录进度（二维码、验证码、结果）。</summary>
    public const string Login = "login";
    /// <summary>服务端看到的好友快照（实时推送，桌面端没登录 CM 时也能看到好友状态）。</summary>
    public const string Friends = "friends";
}

public sealed record ServerHealthDto
{
    public string Product { get; init; } = ServerProtocol.Product;
    public string Version { get; init; } = string.Empty;
    public int Protocol { get; init; } = ServerProtocol.Version;
    public string ServerId { get; init; } = string.Empty;
}

public sealed record ServerPairRequest
{
    public string Code { get; init; } = string.Empty;
    public string DeviceId { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public string? Platform { get; init; }
    public string? AppVersion { get; init; }
}

public sealed record ServerPairResponse
{
    public string Token { get; init; } = string.Empty;
    public string ServerId { get; init; } = string.Empty;
    public string? ServerDeviceId { get; init; }
}

public sealed record ServerPairingCodeDto
{
    public string Code { get; init; } = string.Empty;
    public long ExpiresAt { get; init; }
}

public sealed record ServerStatusDto
{
    public string Version { get; init; } = string.Empty;
    public int Protocol { get; init; } = ServerProtocol.Version;
    public string ServerId { get; init; } = string.Empty;
    public long StartedAt { get; init; }
    public long Now { get; init; }
    public ServerSyncStateDto Sync { get; init; } = new();
    public IReadOnlyList<ServerSteamAccountDto> Accounts { get; init; } = [];
    public IReadOnlyList<ServerDeviceDto> Devices { get; init; } = [];
    public bool LoginInProgress { get; init; }
}

public sealed record ServerSyncStateDto
{
    /// <summary>服务端是否已用同步口令解锁保险库，作为一台设备参与同步。</summary>
    public bool Joined { get; init; }
    public bool VaultExists { get; init; }
    public string? VaultId { get; init; }
    public string? DeviceId { get; init; }
    public long? LastSyncAt { get; init; }
    public string? LastError { get; init; }
}

public static class ServerAccountStates
{
    public const string Online = "online";
    public const string Connecting = "connecting";
    public const string Offline = "offline";
    /// <summary>令牌失效，需要重新登录。</summary>
    public const string Reauth = "reauth";
}

public sealed record ServerSteamAccountDto
{
    public string AccountName { get; init; } = string.Empty;
    public string? SteamId { get; init; }
    public string? PersonaName { get; init; }
    public string? AvatarHash { get; init; }
    public string State { get; init; } = ServerAccountStates.Offline;
    public bool Remembered { get; init; }
    public bool AutoLogin { get; init; }
    public int? PersonaState { get; init; }
    /// <summary>服务端为这个账号续的采集租约到期时间；为空表示服务端没在采集。</summary>
    public long? LeaseExpiresAt { get; init; }
}

public sealed record ServerDeviceDto
{
    public string DeviceId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Platform { get; init; }
    public string? AppVersion { get; init; }
    public long PairedAt { get; init; }
    public long? LastSeenAt { get; init; }
    public bool Online { get; init; }
}

public static class ServerLoginMethods
{
    public const string Qr = "qr";
    public const string Credentials = "credentials";
}

public sealed record ServerLoginStartRequest
{
    public string Method { get; init; } = ServerLoginMethods.Qr;
    public string? AccountName { get; init; }
    public string? Password { get; init; }
    /// <summary>登录后的在线状态。默认隐身（7）：服务端一直在线，不应该让好友看到你 7x24 在线。</summary>
    public int? PersonaState { get; init; }
}

public static class ServerLoginActions
{
    public const string Code = "code";
    public const string Confirm = "confirm";
    public const string UseCode = "useCode";
    public const string Cancel = "cancel";
}

public sealed record ServerLoginInputRequest
{
    public string Action { get; init; } = ServerLoginActions.Cancel;
    public string? Code { get; init; }
}

public sealed record ServerLoginResultDto
{
    public bool Started { get; init; }
    public string? Error { get; init; }
}

public sealed record ServerAccountUpdateRequest
{
    public bool? AutoLogin { get; init; }
    public int? PersonaState { get; init; }
}

public sealed record ServerSyncJoinRequest
{
    public string Passphrase { get; init; } = string.Empty;
}

public sealed record ServerSyncJoinResponse
{
    public bool Success { get; init; }
    public string? Error { get; init; }
}

public sealed record ServerLogLineDto
{
    public long At { get; init; }
    public string Level { get; init; } = "info";
    public string Category { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

public sealed record ServerEvent
{
    public string Type { get; init; } = string.Empty;
    public long At { get; init; }
    public JsonElement? Payload { get; init; }

    public static ServerEvent Create<T>(string type, T payload, long at)
        => new() { Type = type, At = at, Payload = JsonSerializer.SerializeToElement(payload, ServerProtocol.Json) };

    public T? Read<T>() => Payload is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } payload
        ? payload.Deserialize<T>(ServerProtocol.Json)
        : default;
}

public sealed record ServerHelloEvent(string ServerId, string? DeviceId, int Protocol);

public sealed record ServerSegmentEvent(string DeviceId);

public sealed record ServerLoginEvent(string Type, SteamLoginProgressData? Data);

public sealed record ServerFriendsEvent(string AccountName, SteamFriendsSnapshot Snapshot);
