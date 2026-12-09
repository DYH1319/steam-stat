using ElectronNet.Infrastructure;
using ElectronNet.Persistence;
using ElectronNet.Services;
using ElectronNet.Services.Collectors;
using Microsoft.Extensions.Logging;
using SteamStat.Core.Features.Login;
using SteamStat.Core.Settings;

namespace ElectronNet.Hosting;

internal sealed class ApplicationStartupCoordinator(
    IpcMainService ipcMainService,
    MainWindowAccessor mainWindowAccessor,
    WindowStateStore windowState,
    PopoutWindowService popoutWindows,
    PendingRestoreApplier pendingRestoreApplier,
    DatabaseMigrator databaseMigrator,
    DatabaseSnapshotter databaseSnapshotter,
    SemanticLayerService semanticLayer,
    ArchiveSealService archiveSealService,
    CredentialStorageScrubber credentialStorageScrubber,
    SteamLoginService loginService,
    SettingsCoordinator settingsCoordinator,
    GlobalStatusService globalStatusService,
    SteamUserService steamUserService,
    SteamAppService steamAppService,
    UseAppRecordService useAppRecordService,
    ElectronPowerEventsBridge powerEventsBridge,
    PlaytimeHistoryService playtimeHistoryService,
    ScreenshotArchiveService screenshotArchiveService,
    SaveBackupService saveBackupService,
    ProfileHistoryService profileHistoryService,
    AchievementSchemaWatcher achievementSchemaWatcher,
    SessionTagService sessionTagService,
    StoreStatusService storeStatusService,
    WeeklyService weeklyService,
    MemoirJournalService memoirJournal,
    ArchiveCollectionService archiveCollection,
    NintendoService nintendo,
    SyncService syncService,
    ElectronNet.Features.Server.ServerLinkService serverLink,
    PublicDataService publicDataService,
    TrayService trayService,
    RendererProxySync rendererProxySync,
    ElectronNet.Features.LocalApi.LocalApiService localApi,
    ILogger<Program> logger)
{
    /// <summary>
    /// 初始化 Electron App
    /// </summary>
    internal async Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 应用上次暂存的备份恢复（必须在打开数据库之前；旧版本的备份随后由迁移升级）
        await pendingRestoreApplier.ApplyAsync(cancellationToken);

        // 执行数据库迁移
        await databaseMigrator.MigrateAsync(cancellationToken);

        // 语义视图：迁移前已删除（表重建需要），这里按当前口径装回
        await semanticLayer.InstallAsync(cancellationToken);

        // 启动任何出站请求前应用网络设置。
        settingsCoordinator.InitializeNetwork();
        await rendererProxySync.AttachAsync();

        // 多设备同步：安装变更捕获触发器（幂等）并开始定时同步（未连接时什么都不做）
        await syncService.InitializeAsync(cancellationToken);

        // 自建服务端：已配对时连上实时通道（断线自动重连；没配对时什么都不做）
        serverLink.Start();

        // 公共数据层：启动 2 分钟后检查一次，之后每 6 小时检查是否需要刷新（关闭时什么都不做）
        publicDataService.StartSchedule();

        // 启动快照（后台执行，不阻塞启动；两份至少间隔 1 小时，保留份数见设置）
        _ = databaseSnapshotter.SnapshotAsync();

        // 新年后封存上一年（启动 3 分钟后，关闭时什么都不做）
        archiveSealService.StartSchedule();

        // 同步 / 初始化数据
        await globalStatusService.SyncDb(cancellationToken: cancellationToken);
        await steamUserService.SyncDb(cancellationToken);
        // 等级和头像框来自公开接口，部分网络下不通，不能阻塞启动
        _ = steamUserService.SyncDecorationsAsync(cancellationToken);
        await steamAppService.InitDb(cancellationToken);
        await useAppRecordService.InitDb(cancellationToken);

        // 将历史明文登录凭证升级为加密存储
        var upgradedTokenCount = await loginService.EncryptLegacyTokensAsync();
        await credentialStorageScrubber.ScrubAsync(upgradedTokenCount, cancellationToken);

        // 初始化设置和设置相关任务
        await settingsCoordinator.InitializeAsync(cancellationToken, initializeNetwork: false);

        // 初始化界面内容
        await Program.InitializeContent(logger);

        // 初始化主窗口
        await Program.InitializeMainWindow(mainWindowAccessor, settingsCoordinator, windowState, logger);
        // 独立窗口没有托盘入口和菜单，主窗口没了就不该留着
        Program.ElectronMainWindow!.OnClosed += popoutWindows.CloseAll;

        // 添加监听器
        Program.AddAppListeners();
        Program.AddWindowListeners(settingsCoordinator, logger);

        // 创建系统托盘
        trayService.Create();

        // 注册 IPC 处理器
        ipcMainService.RegisterIpcHandlers();

        // 按已保存的选项自动登录 Steam 账号（后台执行，不阻塞启动；失败只记日志）
        _ = loginService.AutoLoginEnabledTokensAsync(cancellationToken);

        // 桥接系统电源事件（睡眠切分会话）
        powerEventsBridge.Attach();

        // 定期快照 Steam 官方累计时长（基线与对账）
        playtimeHistoryService.StartSchedule();

        // 档案扩展：截图索引、存档快照、资料变化（均在后台延迟启动）
        screenshotArchiveService.StartSchedule();
        saveBackupService.StartSchedule();
        profileHistoryService.StartSchedule();
        achievementSchemaWatcher.StartSchedule();

        // 洞察：补打会话标签、每周检查商店状态、周一出刊（都在后台延迟启动）
        sessionTagService.StartSchedule();
        storeStatusService.StartSchedule();
        weeklyService.StartSchedule();

        // 回忆录：每小时检查到期的时光胶囊（启动游戏时另外检查绑定这款游戏的）
        memoirJournal.StartSchedule();

        // 时间敏感的档案采集（延迟几分钟开始，串行运行，状态见采集状态页和档案体检）
        archiveCollection.StartSchedule();

        // Nintendo 游玩记录（实验功能，没启用时每分钟只看一眼设置）
        nintendo.StartSchedule();

        // 本地只读接口（默认关闭；开着时只监听环回地址）
        await localApi.StartAsync(cancellationToken);
    }
}
