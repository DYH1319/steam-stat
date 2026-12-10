using ElectronNet.Services.Collectors;
using ElectronNet.Features.Login.Persistence;
using ElectronNet.Features.SteamCache.Persistence;
using ElectronNet.Features.Sync;
using ElectronNet.Helpers;
using ElectronNet.Hosting;
using ElectronNet.Infrastructure;
using ElectronNet.Jobs;
using ElectronNet.Persistence;
using ElectronNet.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SteamStat.Core.Environment;
using SteamStat.Core.Events;
using SteamStat.Core.Features;
using SteamStat.Core.Features.Friends;
using SteamStat.Core.Features.Library;
using SteamStat.Core.Features.Login;
using SteamStat.Core.Http;
using SteamStat.Core.Steam.Session;
using SteamStat.Core.Settings;
using SteamStat.Core.Steam.Cache;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// 桌面 Host 与自建服务端共用的数据层注册：数据库、档案记录器、采集器、同步、语义视图、周刊与回忆录。
/// 依赖界面的端口（<c>IShellLauncher</c>、<c>IFolderPicker</c>、<c>INintendoLoginWindow</c>）由宿主各自注册。
/// </summary>
public static class SteamStatArchiveServiceCollectionExtensions
{
    public static IServiceCollection AddSteamStatArchive(this IServiceCollection services, AppEnvironment appEnvironment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(appEnvironment);

        services.AddSingleton(appEnvironment);
        services.AddSingleton(appEnvironment.Paths);
        Directory.CreateDirectory(appEnvironment.Paths.DatabaseDirectory);
        services.AddDbContextFactory<ElectronNet.AppDbContext>((provider, options) =>
        {
            var appPaths = provider.GetRequiredService<IAppPaths>();
            options.UseSqlite(SqliteConnectionStrings.Create(appPaths.DatabaseFile));
        });
        services.AddSingleton<DatabaseMigrator>();
        services.AddSingleton<DatabaseSnapshotter>();
        services.AddSingleton<CredentialStorageScrubber>();
        services.AddSingleton<ISteamResourceCacheStore, EfSteamResourceCacheStore>();
        services.AddSingleton<IEventBus, InProcessEventBus>();
        services.AddSingleton<TaskProgressPublisher>();
        services.AddSingleton<LocalFileService>();
        services.AddSingleton<LocalDataSourceService>();
        services.AddSingleton<FileHelper>();
        services.AddSingleton<GlobalStatusService>();
        services.AddSingleton<SteamAppService>();
        services.AddSingleton<UseAppRecordService>();
        services.AddSingleton<DeviceService>();
        services.AddSingleton<SessionManagementService>();
        services.AddSingleton<PlaytimeHistoryService>();
        services.AddSingleton<SessionImportService>();
        services.AddSingleton<StatsDatasetService>();
        services.AddSingleton<SemanticLayerService>();
        services.AddSingleton<StatsExplainService>();
        services.AddSingleton<ArchiveSealService>();
        services.AddSingleton<IEventHandler<AppSettingsChanged>>(provider => provider.GetRequiredService<SemanticLayerService>());
        services.AddSingleton<SteamService>();
        services.AddSingleton<SteamUserService>();
        services.AddSingleton<SteamAppMetadataService>();
        services.AddSingleton<IAppNameResolver>(provider => provider.GetRequiredService<SteamAppMetadataService>());
        services.AddSingleton<IAppMetadataWriter>(provider => provider.GetRequiredService<SteamAppMetadataService>());
        services.AddSingleton<SteamLanguageProvider>();
        services.AddSingleton<ILanguageProvider>(provider => provider.GetRequiredService<SteamLanguageProvider>());
        services.AddSingleton<SteamRichPresenceResolver>();
        services.AddSingleton<IRichPresenceResolver>(provider => provider.GetRequiredService<SteamRichPresenceResolver>());
        services.AddSingleton<FriendStatusRecordService>();
        services.AddSingleton<IFriendStatusRecorder>(provider => provider.GetRequiredService<FriendStatusRecordService>());
        services.AddSingleton<SteamStat.Core.Features.Friends.IRichPresenceRecorder>(provider => provider.GetRequiredService<FriendStatusRecordService>());
        services.AddSingleton<SteamStat.Core.Features.Friends.IRunningGameProbe>(provider => provider.GetRequiredService<UseAppRecordService>());
        services.AddSingleton<AchievementArchiveService>();
        services.AddSingleton<LibraryArchiveService>();
        services.AddSingleton<PlannerService>();
        services.AddSingleton<SteamStat.Core.Features.Achievements.Contracts.ISteamAppOwnershipSource, LicenseOwnershipSource>();
        services.AddSingleton<AchievementSchemaWatcher>();
        services.AddSingleton<ProfileHistoryService>();
        services.AddSingleton<RevealRegistry>();
        services.AddSingleton<ElectronNet.Features.Sync.SyncConfigStore>();
        services.AddSingleton<SyncService>();
        services.AddSingleton<PublicDataService>();
        services.AddSingleton<SteamStat.Core.PublicData.IPublicAchievementSchemaSource>(provider => provider.GetRequiredService<PublicDataService>());
        services.AddSingleton<IEventHandler<UsageSessionEnded>>(provider => provider.GetRequiredService<SyncService>());
        // Tailnet 域名直连，其余同步地址遵循用户设置。重试由下一次同步完成。
        services.AddSingleton(provider => new SyncNetworkProxy(provider.GetRequiredService<SteamNetworkProxy>()));
        services.AddHttpClient(SyncService.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(60))
            .ConfigurePrimaryHttpMessageHandler(provider => new System.Net.Http.SocketsHttpHandler
            {
                Proxy = provider.GetRequiredService<SyncNetworkProxy>(),
                UseProxy = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddSingleton<IEventHandler<FriendsChanged>>(provider => provider.GetRequiredService<ProfileHistoryService>());
        services.AddSingleton<IEventHandler<SteamSessionReady>>(provider => provider.GetRequiredService<ProfileHistoryService>());
        services.AddSingleton<IEventHandler<SteamSessionReady>>(provider => provider.GetRequiredService<SteamUserService>());
        services.AddSingleton<IEventHandler<SteamSessionReady>>(provider => provider.GetRequiredService<AchievementSchemaWatcher>());
        services.AddSingleton<PresenceGroupStore>();
        services.AddSingleton<SteamStat.Core.Features.Friends.IPresenceGroupRecorder>(provider => provider.GetRequiredService<PresenceGroupStore>());
        services.AddSingleton<SteamStat.Core.Features.Friends.PresenceGroupCollector>();
        services.AddSingleton<FriendObservationService>();
        services.AddSingleton<IEventHandler<SteamSessionReady>>(provider => provider.GetRequiredService<FriendObservationService>());
        services.AddSingleton<IEventHandler<SteamSessionEnded>>(provider => provider.GetRequiredService<FriendObservationService>());
        services.AddSingleton<IEventHandler<ElectronNet.Features.Server.CollectionOwnershipChanged>>(provider => provider.GetRequiredService<FriendObservationService>());
        // 自建服务端推算的会话与本机会话重叠时以本机为准（每台设备都跑，删除经同步传播）
        services.AddSingleton<PresenceSessionReconciler>();
        services.AddSingleton<IEventHandler<SyncChangesApplied>>(provider => provider.GetRequiredService<PresenceSessionReconciler>());
        services.AddSingleton<IEventHandler<UsageSessionEnded>>(provider => provider.GetRequiredService<PresenceSessionReconciler>());
        services.AddSingleton<CircleService>();
        services.AddSingleton<IEventHandler<SyncChangesApplied>>(provider => provider.GetRequiredService<CircleService>());
        services.AddSingleton<IEventHandler<SyncChangesApplied>>(provider => provider.GetRequiredService<FriendStatusRecordService>());
        services.AddSingleton<SessionTagService>();
        services.AddSingleton<IEventHandler<UsageSessionEnded>>(provider => provider.GetRequiredService<SessionTagService>());
        services.AddSingleton<IEventHandler<AppSettingsChanged>>(provider => provider.GetRequiredService<SessionTagService>());
        services.AddSingleton<IPublicDataSwitch>(provider => provider.GetRequiredService<PublicDataService>());
        services.AddSingleton<StoreStatusService>();
        services.AddSingleton<StoreArchiveService>();
        services.AddSingleton<PlayerHistoryService>();
        services.AddSingleton<WebArchiveStore>();
        services.AddSingleton<BillingArchive>();
        services.AddSingleton<CommunityArchive>();
        services.AddSingleton<WebArchiveReparser>();
        services.AddSingleton<IArchiveCollector, PlatformPlaytimeCollector>();
        services.AddSingleton<IArchiveCollector, RecordingCollector>();
        services.AddSingleton<IArchiveCollector, WishlistCollector>();
        services.AddSingleton<IArchiveCollector, FamilyCollector>();
        services.AddSingleton<IArchiveCollector, FriendPlaytimeCollector>();
        services.AddSingleton<IArchiveCollector, FriendSinceCollector>();
        services.AddSingleton<IArchiveCollector, PlayerCountCollector>();
        services.AddSingleton<IArchiveCollector, ServerShutdownCollector>();
        services.AddSingleton<IArchiveCollector, BillingCollector>();
        services.AddSingleton<IArchiveCollector, CommunityCollector>();
        services.AddSingleton<IArchiveCollector, YearInReviewCollector>();
        services.AddSingleton<IArchiveCollector, CloudSaveTraceCollector>();
        services.AddSingleton<ArchiveCollectionService>();
        services.AddSingleton<ArchiveQueryService>();
        services.AddSingleton<StoreRegionService>();
        services.AddSingleton<SimulatorService>();
        services.AddSingleton<SteamStat.Core.Insights.IInsightCatalog, ElectronNet.Features.Insights.HostInsightCatalog>();
        services.AddSingleton<InsightService>();
        services.AddSingleton<WeeklyService>();
        services.AddSingleton<IWeeklyYearSource>(provider => provider.GetRequiredService<WeeklyService>());
        services.AddSingleton<IEventHandler<UsageSessionEnded>>(provider => provider.GetRequiredService<WeeklyService>());
        services.AddSingleton<SteamStat.Core.Memoir.IMemoirCatalog, ElectronNet.Features.Memoir.HostMemoirCatalog>();
        services.AddSingleton<MemoirService>();
        services.AddSingleton<MemoirJournalService>();
        services.AddSingleton<IEventHandler<UsageSessionStarted>>(provider => provider.GetRequiredService<MemoirJournalService>());
        // AI、审计日志和本地只读接口（第十一节）：工具只有一份，AI、MCP、REST、命令行和隐藏终端共用
        services.AddSingleton<ElectronNet.Features.Assistant.ArchiveToolCatalog>();
        services.AddSingleton<ElectronNet.Features.Assistant.AuditLog>();
        services.AddSingleton<ElectronNet.Features.Assistant.AssistantKeyStore>();
        services.AddSingleton<ElectronNet.Features.Assistant.CommandRunner>();
        services.AddSingleton<AssistantService>();
        services.AddSingleton<IEventHandler<WeeklyIssuePublished>>(provider => provider.GetRequiredService<AssistantService>());
        // 模型服务只走用户配置的代理（环回地址的 Ollama 始终直连），不经 Steam 的配额 / 连通性观测管道
        services.AddHttpClient(AssistantService.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(180))
            .ConfigurePrimaryHttpMessageHandler(provider => new System.Net.Http.SocketsHttpHandler
            {
                Proxy = provider.GetRequiredService<SteamStat.Core.Http.SteamNetworkProxy>(),
                UseProxy = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        // Nintendo 游玩记录（实验功能）：只走用户配置的代理，不经 Steam 的配额 / 连通性观测管道；不自动跳转
        services.AddHttpClient(SteamStat.Core.Nintendo.NintendoClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(provider => new System.Net.Http.SocketsHttpHandler
            {
                Proxy = provider.GetRequiredService<SteamStat.Core.Http.SteamNetworkProxy>(),
                UseProxy = true,
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddSingleton<SteamStat.Core.Nintendo.NintendoClient>();
        services.AddSingleton<NintendoService>();
        services.AddSingleton<INintendoWeeklySource>(provider => provider.GetRequiredService<NintendoService>());
        services.AddSingleton<SteamAppImagesService>();
        services.AddSingleton<ISteamLoginTokenStore, SteamLoginTokenStore>();
        return services;
    }
}
