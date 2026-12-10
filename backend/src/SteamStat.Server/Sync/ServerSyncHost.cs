using ElectronNet.Infrastructure;
using ElectronNet.Services;
using SteamStat.Contracts.Ipc;
using SteamStat.Core.Events;
using SteamStat.Core.Server;
using SteamStat.Core.Sync;
using SteamStat.Server.Hosting;
using SteamStat.Server.Realtime;

namespace SteamStat.Server.Sync;

/// <summary>
/// 服务端的同步角色有两个：
/// <list type="number">
/// <item>同步存储：设备经 HTTP 读写 {data}/SyncStore/vault 下的加密对象，服务端只看对象名，不需要密钥就能转存。</item>
/// <item>一台同步设备：用户用同步口令把服务端加入保险库之后，服务端拉取各设备的变更（拿到追踪名单），
/// 并把自己 7x24 记下的好友档案推上去。它直接读写本地的同一个目录，不经网络。</item>
/// </list>
/// 任何设备写了新段，都会经实时通道通知其他设备立即拉取。
/// </summary>
internal sealed class ServerSyncHost(
    ServerOptions options,
    SyncService syncService,
    ServerEventHub hub,
    DeviceService deviceService,
    ILogger<ServerSyncHost> logger) : IEventHandler<SyncSegmentsWritten>
{
    internal const string RemoteRoot = "vault";
    /// <summary>服务端写得勤（好友记录），一分钟合成一段；快照之间允许更多段，避免频繁全量导出。</summary>
    internal static readonly TimeSpan PushDelay = TimeSpan.FromMinutes(1);
    internal const int CompactSegments = 2000;

    private readonly LocalFolderSyncStorage _storage = new(options.SyncStoreDirectory, RemoteRoot);

    public ISyncStorage Storage => _storage;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(options.SyncStoreDirectory);
        syncService.EnableRealtime(PushDelay);
        syncService.CompactSegments = CompactSegments;
        syncService.RunAfterSetup = true;
        await syncService.InitializeAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ServerSyncStateDto> GetStateAsync(CancellationToken cancellationToken)
    {
        var status = await syncService.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return new ServerSyncStateDto
        {
            Joined = status.Enabled && !status.Locked,
            VaultExists = await _storage.GetAsync(SyncVaultFile.Key, cancellationToken).ConfigureAwait(false) != null,
            VaultId = status.VaultId,
            DeviceId = deviceService.CurrentDeviceId,
            LastSyncAt = status.LastSyncAt,
            LastError = status.LastError
        };
    }

    /// <summary>用同步口令加入保险库（保险库还不存在时用这个口令创建）。</summary>
    public async Task<ServerSyncJoinResponse> JoinAsync(string passphrase, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(passphrase) || passphrase.Length > 1024) return new ServerSyncJoinResponse { Error = "invalid" };
        var result = await syncService.SetupAsync(new SyncSetupRequest
        {
            Connection = new SyncConnectRequest
            {
                Config = new SyncConfigDto
                {
                    Backend = "folder",
                    FolderPath = options.SyncStoreDirectory,
                    RemoteRoot = RemoteRoot,
                    IntervalMinutes = 5,
                    AutoSync = true
                }
            },
            Passphrase = IpcSecret.Encode(passphrase)
        }, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Server sync join finished (success: {Success}, error: {Error})", result.Success, result.Error);
        return new ServerSyncJoinResponse { Success = result.Success, Error = result.Error };
    }

    public Task<bool> LeaveAsync(CancellationToken cancellationToken)
        => syncService.DisableAsync(new SyncDisableRequest { ForgetCredentials = true }, cancellationToken);

    /// <summary>设备写入了一个对象。是新段时通知其他设备，并让服务端自己尽快拉取。</summary>
    public void OnObjectWritten(string deviceId, string key)
    {
        if (SyncSegment.ParseObjectKey(key) == null) return;
        hub.Broadcast(ServerEventTypes.Segment, new ServerSegmentEvent(deviceId), exceptDeviceId: deviceId);
        syncService.RequestRun("remote");
    }

    /// <summary>服务端自己推送了新段。</summary>
    public Task HandleAsync(SyncSegmentsWritten message, CancellationToken cancellationToken)
    {
        hub.Broadcast(ServerEventTypes.Segment, new ServerSegmentEvent(message.DeviceId));
        return Task.CompletedTask;
    }

    internal static bool IsNoticeKey(string key)
        => key is { Length: 77 } && key.StartsWith("notices/", StringComparison.Ordinal)
            && key.EndsWith(".ssec", StringComparison.Ordinal) && key.AsSpan(8, 64).ToString().All(char.IsAsciiHexDigit);

    /// <summary>设备只能写自己目录下的对象，以及保险库文件（创建同步、修改口令）。</summary>
    internal static bool CanWrite(string deviceId, string key)
        => key == SyncVaultFile.Key || key.StartsWith($"devices/{deviceId}/", StringComparison.Ordinal);
}
