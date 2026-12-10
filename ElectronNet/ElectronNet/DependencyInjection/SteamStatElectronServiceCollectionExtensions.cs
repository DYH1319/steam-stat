using ElectronNet.Services.Collectors;
using ElectronNet.Features.Diagnostics;
using ElectronNet.Features.Login.Persistence;
using ElectronNet.Features.SteamCache.Persistence;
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
using SteamStat.Core.Steam.Session;
using SteamStat.Core.Settings;
using SteamStat.Core.Steam.Cache;

namespace Microsoft.Extensions.DependencyInjection;

public static class SteamStatElectronServiceCollectionExtensions
{
    public static IServiceCollection AddSteamStatElectron(this IServiceCollection services, AppEnvironment appEnvironment, AppDistribution? distribution = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(appEnvironment);

        services.AddSteamStatArchive(appEnvironment);
        services.AddSingleton(distribution ?? (appEnvironment.IsDevelopment ? AppDistribution.Development : AppDistribution.FromKind("installer", null, null)));
        services.AddSingleton<PendingRestoreApplier>();
        services.AddSingleton<MainWindowAccessor>();
        services.AddSingleton<IMainWindowAccessor>(provider => provider.GetRequiredService<MainWindowAccessor>());
        services.AddSingleton(provider => new WindowStateStore(
            provider.GetRequiredService<AppEnvironment>().Paths.UserDataDirectory,
            provider.GetRequiredService<ILogger<WindowStateStore>>()));
        services.AddSingleton<PopoutWindowService>();
        services.AddSingleton<IPopoutWindows>(provider => provider.GetRequiredService<PopoutWindowService>());
        services.AddSingleton<AppearanceService>();
        services.AddSingleton<ElectronIpcEventForwarder>();
        services.AddSingleton<IEventHandler<LoginUsersChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<SteamLoginProgressChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<FriendsChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<UpdaterStateChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<AchievementArchiveSyncChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<TrayCommandIssued>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<SaveBackupProgressChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<SyncProgressChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<SyncArchiveChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<TaskProgressChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<AppSettingsChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<WeeklyIssuePublished>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<PreviouslyOnReady>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<TimeCapsuleReady>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IAutoStartManager, ElectronAutoStartManager>();
        services.AddSingleton<IWindowPreferences, ElectronWindowPreferences>();
        services.AddSingleton<IElectronAutoUpdater, ElectronAutoUpdater>();
        services.AddSingleton<IShellLauncher, ElectronShellLauncher>();
        services.AddSingleton<IFolderPicker, ElectronFolderPicker>();
        // 自建服务端（可选）：配对、实时通道、采集租约、经服务端的同步存储
        services.AddSingleton<ElectronNet.Features.Server.ServerConnectionStore>();
        services.AddSingleton<ElectronNet.Features.Server.ServerLinkService>();
        services.AddSingleton<ElectronNet.Features.Server.ICollectionOwnership>(provider => provider.GetRequiredService<ElectronNet.Features.Server.ServerLinkService>());
        services.AddSingleton<IServerSyncStorageFactory, ElectronNet.Features.Server.ServerSyncStorageFactory>();
        services.AddSingleton<IEventHandler<ElectronNet.Features.Server.ServerLinkChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<ElectronNet.Features.Server.ServerLoginProgress>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<ElectronNet.Features.Server.ServerFriendsReceived>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IReleaseFeedClient, GitHubReleaseFeedClient>();
        services.AddSingleton<UpdateService>();
        services.AddSingleton<IUpdaterController, ElectronUpdaterController>();
        services.AddSingleton<ArchiveHealthService>();
        services.AddSingleton<ElectronPowerEventsBridge>();
        services.AddSingleton<ScreenshotArchiveService>();
        services.AddSingleton<SaveBackupService>();
        services.AddSingleton<SaveAnalysisService>();
        services.AddSingleton<DataExportService>();
        services.AddSingleton<BackupService>();
        services.AddSingleton<IEventHandler<UsageSessionEnded>>(provider => provider.GetRequiredService<SaveBackupService>());
        services.AddSingleton<IEventHandler<UsageSessionEnded>>(provider => provider.GetRequiredService<ScreenshotArchiveService>());
        services.AddSingleton<ExchangeCardService>();
        services.AddSingleton<PosterExportService>();
        services.AddSingleton<StaticSiteService>();
        services.AddSingleton<IEventHandler<AssistantProgressChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<ElectronNet.Features.Nintendo.INintendoLoginWindow, ElectronNet.Features.Nintendo.ElectronNintendoLoginWindow>();
        services.AddSingleton<IEventHandler<NintendoStatusChanged>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<IEventHandler<NintendoLoginFinished>>(provider => provider.GetRequiredService<ElectronIpcEventForwarder>());
        services.AddSingleton<ElectronNet.Features.LocalApi.LocalApiService>();
        services.AddSingleton<IEventHandler<AppSettingsChanged>>(provider => provider.GetRequiredService<ElectronNet.Features.LocalApi.LocalApiService>());
        services.AddSingleton<ApplicationCleanupService>(provider => new ApplicationCleanupService(
            () => ElectronNet.Program.Cleanup(
                provider.GetRequiredService<SteamLoginService>(),
                provider.GetRequiredService<ILogger<ElectronNet.Program>>())));
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<ApplicationCleanupService>());
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<UpdateService>());
        services.AddSingleton<UpdateAppRunningStatusJob>();
        services.AddSingleton<IAppRunningStatusJobController>(provider => provider.GetRequiredService<UpdateAppRunningStatusJob>());
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<UpdateAppRunningStatusJob>());
        services.AddSingleton<TrayService>();
        services.AddSingleton<DesktopNotificationService>();
        services.AddSingleton<DiagnosticsRedactionProvider>();
        services.AddSingleton<ICrashReportSink, GitHubIssueCrashReportSink>();
        // 自动上报只走用户配置的代理，不经 Steam 的配额 / 连通性观测管道
        services.AddHttpClient(SentryCrashReportUploader.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(provider => new System.Net.Http.SocketsHttpHandler
            {
                Proxy = provider.GetRequiredService<SteamStat.Core.Http.SteamNetworkProxy>(),
                UseProxy = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddSingleton<ICrashReportUploader, SentryCrashReportUploader>();
        services.AddSingleton<CrashReportService>();
        services.AddSingleton<ICrashReportController>(provider => provider.GetRequiredService<CrashReportService>());
        services.AddSingleton<DiagnosticsService>();
        services.AddSingleton<IpcRequestBinder>();
        services.AddSingleton<IIpcFailureRecorder>(provider => provider.GetRequiredService<CrashReportService>());
        services.AddSingleton<IpcFailurePolicy>();
        services.AddSingleton<ShellIpcPolicy>();
        services.AddSingleton<IpcMainService>();
        services.AddSingleton<RendererProxySync>();
        services.AddSingleton<ApplicationStartupCoordinator>();
        return services;
    }
}
