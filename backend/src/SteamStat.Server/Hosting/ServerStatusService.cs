using System.Reflection;
using SteamStat.Core.Server;
using SteamStat.Server.Auth;
using SteamStat.Server.Realtime;
using SteamStat.Server.Steam;
using SteamStat.Server.Sync;

namespace SteamStat.Server.Hosting;

internal sealed class ServerStatusService(
    ServerAuthStore auth,
    ServerSteamAccounts accounts,
    ServerSyncHost sync,
    ServerEventHub hub,
    TimeProvider timeProvider)
{
    private readonly long _startedAt = timeProvider.GetUtcNow().ToUnixTimeSeconds();

    public static string Version { get; } = typeof(ServerStatusService).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public ServerHealthDto Health() => new() { Version = Version, ServerId = auth.ServerId };

    public async Task<ServerStatusDto> GetAsync(CancellationToken cancellationToken)
        => new()
        {
            Version = Version,
            ServerId = auth.ServerId,
            StartedAt = _startedAt,
            Now = timeProvider.GetUtcNow().ToUnixTimeSeconds(),
            Sync = await sync.GetStateAsync(cancellationToken).ConfigureAwait(false),
            Accounts = accounts.GetAccounts(),
            Devices = auth.Devices(hub.IsOnline),
            LoginInProgress = accounts.LoginInProgress
        };
}

/// <summary>
/// 每两秒合并推送一次好友快照；状态有变化时立即推、没变化也每分钟推一次（顺带续采集租约）。
/// </summary>
internal sealed class ServerHeartbeat(
    ServerSteamAccounts accounts,
    ServerStatusService status,
    ServerEventHub hub,
    ILogger<ServerHeartbeat> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);
    private const int StatusEveryTicks = 30;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick);
        var ticks = 0;
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                if (hub.ConnectionCount == 0)
                {
                    accounts.TakeStatusDirty();
                    continue;
                }
                accounts.FlushFriends();
                if (accounts.TakeStatusDirty() || ++ticks % StatusEveryTicks == 0)
                    hub.Broadcast(ServerEventTypes.Status, await status.GetAsync(stoppingToken).ConfigureAwait(false));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Server heartbeat failed");
            }
        }
    }
}
