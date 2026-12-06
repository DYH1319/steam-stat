using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SteamStat.Core.Environment;
using SteamStat.Core.Platform;

namespace ElectronNet.Features.Server;

internal sealed record ServerConnection(Uri BaseUri, string Token, string? ServerId, long PairedAt);

/// <summary>
/// {UserData}/Server/connection.json：服务端地址、服务端 ID 和本机的设备令牌（经 DPAPI / libsecret 保护）。
/// 不能安全保存时令牌只留在本次运行的内存里。不进手动备份、同步和诊断包。
/// </summary>
internal sealed class ServerConnectionStore(IAppPaths appPaths, ISecretStore secretStore, ILogger<ServerConnectionStore> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly Lock _lock = new();
    private ServerConnection? _memory;

    private string FilePath => Path.Combine(appPaths.UserDataDirectory, "Server", "connection.json");

    public bool CanPersist => secretStore.CanPersist;

    public ServerConnection? Read()
    {
        lock (_lock)
        {
            if (_memory != null) return _memory;
            try
            {
                if (!File.Exists(FilePath)) return null;
                var file = JsonSerializer.Deserialize<ConnectionFile>(File.ReadAllText(FilePath));
                if (file?.Url == null || file.Token == null) return null;
                var token = secretStore.Unprotect(file.Token);
                var uri = SteamStat.Core.Server.ServerProtocol.NormalizeBaseUri(file.Url);
                return token == null || uri == null ? null : new ServerConnection(uri, token, file.ServerId, file.PairedAt);
            }
            catch (Exception exception) when (exception is JsonException or IOException)
            {
                logger.LogWarning(exception, "Failed to read the server connection");
                return null;
            }
        }
    }

    public void Save(ServerConnection connection)
    {
        lock (_lock)
        {
            if (!secretStore.CanPersist)
            {
                _memory = connection;
                return;
            }
            var file = new ConnectionFile
            {
                Url = connection.BaseUri.ToString(),
                ServerId = connection.ServerId,
                PairedAt = connection.PairedAt,
                Token = secretStore.Protect(connection.Token) ?? throw new InvalidOperationException("The device token could not be protected.")
            };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(file, JsonOptions));
            File.Move(temporary, FilePath, overwrite: true);
            _memory = null;
        }
    }

    public void Delete()
    {
        lock (_lock)
        {
            _memory = null;
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
    }

    private sealed class ConnectionFile
    {
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("serverId")] public string? ServerId { get; set; }
        [JsonPropertyName("token")] public string? Token { get; set; }
        [JsonPropertyName("pairedAt")] public long PairedAt { get; set; }
    }
}
