using ElectronNet.Persistence;
using ElectronNet.Services;
using ElectronNet.Services.Collectors;
using SteamStat.Core.Features.Login;
using SteamStat.Core.Settings;
using SteamStat.Server.Sync;

namespace SteamStat.Server.Hosting;

/// <summary>
/// 服务端的启动顺序（在开始监听端口之前完成迁移）：迁移 → 语义视图 → 同步 → 恢复中断的会话 → 自动登录 Steam → 各项定时采集。
/// 和桌面端相比，没有本机 Steam 相关的初始化（注册表、本机账号、截图、存档、录像）。
/// </summary>
internal sealed class ServerStartup(
    DatabaseMigrator databaseMigrator,
    DatabaseSnapshotter databaseSnapshotter,
    SemanticLayerService semanticLayer,
    ServerSyncHost syncHost,
    UseAppRecordService useAppRecordService,
    SettingsCoordinator settingsCoordinator,
    SteamLoginService loginService,
    PlaytimeHistoryService playtimeHistoryService,
    ProfileHistoryService profileHistoryService,
    AchievementSchemaWatcher achievementSchemaWatcher,
    ArchiveCollectionService archiveCollection,
    PublicDataService publicDataService,
    ILogger<ServerStartup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await databaseMigrator.MigrateAsync(cancellationToken).ConfigureAwait(false);
        await semanticLayer.InstallAsync(cancellationToken).ConfigureAwait(false);
        await syncHost.InitializeAsync(cancellationToken).ConfigureAwait(false);
        _ = databaseSnapshotter.SnapshotAsync();
        await useAppRecordService.InitDb(cancellationToken).ConfigureAwait(false);
        await settingsCoordinator.InitializeAsync(cancellationToken).ConfigureAwait(false);
        publicDataService.StartSchedule();

        // 自动登录不阻塞启动：CM 连不上时也要先把同步存储和网页提供出来
        _ = loginService.AutoLoginEnabledTokensAsync(CancellationToken.None);

        playtimeHistoryService.StartSchedule();
        profileHistoryService.StartSchedule();
        achievementSchemaWatcher.StartSchedule();
        archiveCollection.StartSchedule();
        logger.LogInformation("Steam Stat server {Version} is ready", ServerStatusService.Version);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
