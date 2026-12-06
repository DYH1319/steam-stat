using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SteamStat.Core.Server;
using SteamStat.Server.Hosting;

namespace SteamStat.Server.Auth;

internal enum ServerPrincipalKind
{
    Admin,
    Device
}

internal sealed record ServerPrincipal(ServerPrincipalKind Kind, string? DeviceId);

/// <summary>
/// 配对与令牌：管理令牌（网页用，可以生成配对码）、每台设备一个令牌（只存 SHA-256）、一次性配对码（十分钟有效）。
/// 文件 server-auth.json 权限 0600。一个服务端只服务一个人，所以没有用户体系。
/// </summary>
internal sealed class ServerAuthStore
{
    internal static readonly TimeSpan PairingCodeLifetime = TimeSpan.FromMinutes(10);
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 8;
    private const int MaxDevices = 64;
    private const int MaxPendingCodes = 16;
    internal const int MinAdminTokenLength = 24;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ServerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ServerAuthStore> _logger;
    private readonly Lock _lock = new();
    private readonly AuthFile _file;
    private readonly string _adminTokenHash;

    public ServerAuthStore(ServerOptions options, TimeProvider timeProvider, ILogger<ServerAuthStore> logger)
    {
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _file = Load(options.AuthFile) ?? new AuthFile { ServerId = "srv_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)) };
        if (options.AdminToken != null)
        {
            if (options.AdminToken.Length < MinAdminTokenLength)
                throw new InvalidOperationException($"STEAM_STAT_SERVER_ADMIN_TOKEN must be at least {MinAdminTokenLength} characters long.");
            _adminTokenHash = Hash(options.AdminToken);
        }
        else if (_file.AdminTokenHash is { Length: > 0 } saved && File.Exists(options.AdminTokenFile))
        {
            _adminTokenHash = saved;
        }
        else
        {
            var token = NewToken(ServerProtocol.AdminTokenPrefix);
            PrivateFile.WriteAllText(options.AdminTokenFile, token + "\n");
            _adminTokenHash = Hash(token);
            _file.AdminTokenHash = _adminTokenHash;
            _logger.LogWarning("Generated a new admin token; read it from {AdminTokenFile} to open the web page and pair devices", options.AdminTokenFile);
        }
        Save();
    }

    public string ServerId => _file.ServerId;

    public ServerPrincipal? Authenticate(string? bearer)
    {
        if (string.IsNullOrEmpty(bearer) || bearer.Length > 256) return null;
        var hash = Hash(bearer);
        if (FixedEquals(hash, _adminTokenHash)) return new ServerPrincipal(ServerPrincipalKind.Admin, null);
        if (!bearer.StartsWith(ServerProtocol.DeviceTokenPrefix, StringComparison.Ordinal)) return null;
        lock (_lock)
        {
            var device = _file.Devices.FirstOrDefault(item => FixedEquals(item.TokenHash, hash));
            if (device == null) return null;
            var now = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
            // 最后在线时间每分钟最多写一次盘
            if (device.LastSeenAt is not { } seen || now - seen >= 60)
            {
                device.LastSeenAt = now;
                Save();
            }
            return new ServerPrincipal(ServerPrincipalKind.Device, device.DeviceId);
        }
    }

    public ServerPairingCodeDto CreatePairingCode()
    {
        var code = string.Create(CodeLength, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        });
        var expiresAt = _timeProvider.GetUtcNow().Add(PairingCodeLifetime).ToUnixTimeSeconds();
        lock (_lock)
        {
            Prune();
            if (_file.PairingCodes.Count >= MaxPendingCodes) _file.PairingCodes.RemoveAt(0);
            _file.PairingCodes.Add(new PairingCodeEntry { CodeHash = Hash(code), ExpiresAt = expiresAt });
            Save();
        }
        return new ServerPairingCodeDto { Code = code, ExpiresAt = expiresAt };
    }

    /// <summary>用配对码（或管理令牌）换设备令牌。同一台设备再次配对会换一个新令牌，旧的作废。</summary>
    public ServerPairResponse? Pair(ServerPairRequest request)
    {
        var code = request.Code.Trim().Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        var deviceId = request.DeviceId.Trim();
        if (code.Length == 0 || code.Length > 256 || !IsDeviceId(deviceId)) return null;
        var codeHash = Hash(code.ToUpperInvariant());
        var now = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
        lock (_lock)
        {
            Prune();
            var entry = _file.PairingCodes.FirstOrDefault(item => FixedEquals(item.CodeHash, codeHash));
            var isAdmin = FixedEquals(Hash(request.Code.Trim()), _adminTokenHash);
            if (entry == null && !isAdmin) return null;
            if (entry != null) _file.PairingCodes.Remove(entry);
            _file.Devices.RemoveAll(item => item.DeviceId == deviceId);
            if (_file.Devices.Count >= MaxDevices) return null;
            var token = NewToken(ServerProtocol.DeviceTokenPrefix);
            _file.Devices.Add(new DeviceEntry
            {
                DeviceId = deviceId,
                Name = Clip(request.DeviceName, 128) is { Length: > 0 } name ? name : deviceId[..8],
                Platform = Clip(request.Platform, 32),
                AppVersion = Clip(request.AppVersion, 32),
                TokenHash = Hash(token),
                PairedAt = now,
                LastSeenAt = now
            });
            Save();
            _logger.LogInformation("Paired device {DeviceId}", deviceId);
            return new ServerPairResponse { Token = token, ServerId = _file.ServerId };
        }
    }

    public bool Unpair(string deviceId)
    {
        lock (_lock)
        {
            var removed = _file.Devices.RemoveAll(item => item.DeviceId == deviceId) > 0;
            if (removed)
            {
                Save();
                _logger.LogInformation("Unpaired device {DeviceId}", deviceId);
            }
            return removed;
        }
    }

    public bool IsPaired(string deviceId)
    {
        lock (_lock) return _file.Devices.Any(item => item.DeviceId == deviceId);
    }

    public IReadOnlyList<ServerDeviceDto> Devices(Func<string, bool> isOnline)
    {
        lock (_lock)
        {
            return _file.Devices
                .OrderByDescending(item => item.LastSeenAt ?? item.PairedAt)
                .Select(item => new ServerDeviceDto
                {
                    DeviceId = item.DeviceId,
                    Name = item.Name,
                    Platform = item.Platform,
                    AppVersion = item.AppVersion,
                    PairedAt = item.PairedAt,
                    LastSeenAt = item.LastSeenAt,
                    Online = isOnline(item.DeviceId)
                })
                .ToList();
        }
    }

    /// <summary>设备 ID 就是桌面端 device 表的 ID（32 位十六进制），同步时它只能写 devices/{自己}/ 下的对象。</summary>
    internal static bool IsDeviceId(string value) => value.Length is >= 8 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private void Prune()
    {
        var now = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
        _file.PairingCodes.RemoveAll(item => item.ExpiresAt <= now);
    }

    private void Save()
    {
        try
        {
            PrivateFile.WriteAllText(_options.AuthFile, JsonSerializer.Serialize(_file, JsonOptions));
        }
        catch (IOException exception)
        {
            _logger.LogError(exception, "Failed to save the pairing records");
        }
    }

    private static AuthFile? Load(string path)
    {
        if (!File.Exists(path)) return null;
        var file = JsonSerializer.Deserialize<AuthFile>(File.ReadAllText(path));
        return file is { ServerId.Length: > 0 } ? file : throw new InvalidDataException($"{path} is damaged.");
    }

    private static string NewToken(string prefix) => prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    internal static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool FixedEquals(string left, string right)
        => left.Length == right.Length && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));

    private static string? Clip(string? value, int length)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = new string(value.Trim().Where(c => !char.IsControl(c)).ToArray());
        return trimmed.Length <= length ? trimmed : trimmed[..length];
    }

    private sealed class AuthFile
    {
        [JsonPropertyName("serverId")] public string ServerId { get; set; } = string.Empty;
        [JsonPropertyName("adminTokenHash")] public string? AdminTokenHash { get; set; }
        [JsonPropertyName("devices")] public List<DeviceEntry> Devices { get; set; } = [];
        [JsonPropertyName("pairingCodes")] public List<PairingCodeEntry> PairingCodes { get; set; } = [];
    }

    private sealed class DeviceEntry
    {
        [JsonPropertyName("deviceId")] public string DeviceId { get; set; } = string.Empty;
        [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
        [JsonPropertyName("platform")] public string? Platform { get; set; }
        [JsonPropertyName("appVersion")] public string? AppVersion { get; set; }
        [JsonPropertyName("tokenHash")] public string TokenHash { get; set; } = string.Empty;
        [JsonPropertyName("pairedAt")] public long PairedAt { get; set; }
        [JsonPropertyName("lastSeenAt")] public long? LastSeenAt { get; set; }
    }

    private sealed class PairingCodeEntry
    {
        [JsonPropertyName("codeHash")] public string CodeHash { get; set; } = string.Empty;
        [JsonPropertyName("expiresAt")] public long ExpiresAt { get; set; }
    }
}
