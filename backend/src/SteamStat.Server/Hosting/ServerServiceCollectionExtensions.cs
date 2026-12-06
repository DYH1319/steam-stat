using ElectronNet.Features.Server;
using ElectronNet.Services;
using SteamStat.Core.Events;
using SteamStat.Server.Auth;
using SteamStat.Server.Realtime;
using SteamStat.Server.Steam;
using SteamStat.Server.Sync;

namespace SteamStat.Server.Hosting;

internal static class ServerServiceCollectionExtensions
{
    public static IServiceCollection AddSteamStatServer(this IServiceCollection services, ServerOptions options, ServerLogBuffer logBuffer)
    {
        services.AddSingleton(options);
        services.AddSingleton(logBuffer);
        services.AddSingleton<ServerAuthStore>();
        services.AddSingleton<SteamStat.Server.Api.AuthFailureLimiter>();
        services.AddSingleton<ServerEventHub>();
        services.AddSingleton<ServerSyncHost>();
        services.AddSingleton<IEventHandler<SyncSegmentsWritten>>(provider => provider.GetRequiredService<ServerSyncHost>());
        services.AddSingleton<ServerSteamAccounts>();
        services.AddSingleton<IEventHandler<SteamLoginProgressChanged>>(provider => provider.GetRequiredService<ServerSteamAccounts>());
        services.AddSingleton<IEventHandler<FriendsChanged>>(provider => provider.GetRequiredService<ServerSteamAccounts>());
        services.AddSingleton<IEventHandler<SteamSessionReady>>(provider => provider.GetRequiredService<ServerSteamAccounts>());
        services.AddSingleton<IEventHandler<SteamSessionEnded>>(provider => provider.GetRequiredService<ServerSteamAccounts>());
        services.AddSingleton<PresenceSessionRecorder>();
        services.AddSingleton<IEventHandler<FriendsChanged>>(provider => provider.GetRequiredService<PresenceSessionRecorder>());
        services.AddSingleton<IEventHandler<SteamSessionEnded>>(provider => provider.GetRequiredService<PresenceSessionRecorder>());
        // 服务端自己就是采集者
        services.AddSingleton<ICollectionOwnership, LocalCollectionOwnership>();
        services.AddSingleton<ServerStatusService>();
        services.AddHostedService<ServerStartup>();
        services.AddHostedService<ServerHeartbeat>();
        return services;
    }
}

internal sealed class LocalCollectionOwnership : ICollectionOwnership
{
    public bool IsLocalCollector(string accountName) => true;
}
