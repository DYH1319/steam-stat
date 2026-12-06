using ElectronNet.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SteamStat.Core.Events;

namespace ElectronNet.Services;

/// <summary>
/// 从账号本人的在线状态推算游玩会话（只在自建服务端上注册）。
/// 在没装 Steam Stat 的设备上玩（Steam Deck 游戏模式、别的电脑）时，服务端从 CM 看到「本人正在玩 X」，
/// 写一条 source = presence 的会话：没有空闲和前台时长，精度到 CM 推送的时间。
/// 和任何设备本机记录的会话重叠时以本机为准，重叠的推算会话由 <see cref="PresenceSessionReconciler"/> 删掉（删除经同步传播）。
/// </summary>
internal sealed class PresenceSessionRecorder(
    IDbContextFactory<AppDbContext> dbContextFactory,
    DeviceService deviceService,
    TimeProvider timeProvider,
    ILogger<PresenceSessionRecorder> logger) : IEventHandler<FriendsChanged>, IEventHandler<SteamSessionEnded>, IAsyncDisposable
{
    internal const string Source = "presence";
    internal const string EndReason = "presence";
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, OpenSession> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string SteamId, int AppId)> _suppressed = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _disposed;

    public async Task HandleAsync(FriendsChanged message, CancellationToken cancellationToken)
    {
        var self = message.Data.CurrentUser;
        if (string.IsNullOrEmpty(self.SteamId)) return;
        var appId = ParseAppId(self.GameId);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0) return;
            var now = (int)timeProvider.GetUtcNow().ToUnixTimeSeconds();
            if (_open.TryGetValue(message.AccountName, out var open))
            {
                if (open.AppId == appId && open.SteamId == self.SteamId)
                {
                    if (now - open.LastBeat < HeartbeatInterval.TotalSeconds) return;
                    if (await BeatAsync(open.RecordId, now, cancellationToken).ConfigureAwait(false))
                    {
                        _open[message.AccountName] = open with { LastBeat = now };
                    }
                    else
                    {
                        // 被其他设备的本机会话取代（删除经同步到达）：这一局不再记
                        _open.Remove(message.AccountName);
                        _suppressed[message.AccountName] = (open.SteamId, open.AppId);
                    }
                    return;
                }
                await CloseAsync(open, now, cancellationToken).ConfigureAwait(false);
                _open.Remove(message.AccountName);
            }
            if (appId == 0)
            {
                _suppressed.Remove(message.AccountName);
                return;
            }
            if (_suppressed.TryGetValue(message.AccountName, out var suppressed))
            {
                if (suppressed == (self.SteamId, appId)) return;
                _suppressed.Remove(message.AccountName);
            }
            var id = await StartAsync(self.SteamId, appId, now, cancellationToken).ConfigureAwait(false);
            if (id != null) _open[message.AccountName] = new OpenSession(id.Value, self.SteamId, appId, now);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Failed to record a presence session");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>CM 会话断了就看不到了：以最后一次心跳结束，不把看不见的时间算成在玩。</summary>
    public async Task HandleAsync(SteamSessionEnded message, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_open.Remove(message.AccountName, out var open))
                await CloseAsync(open, open.LastBeat, cancellationToken).ConfigureAwait(false);
            _suppressed.Remove(message.AccountName);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>只接受 Steam 应用：非 Steam 快捷方式的 gameid 是 64 位，解析不成 32 位。</summary>
    internal static int ParseAppId(string? gameId)
        => uint.TryParse(gameId, out var value) && value is > 0 and <= int.MaxValue ? (int)value : 0;

    private async Task<int?> StartAsync(string steamId, int appId, int now, CancellationToken cancellationToken)
    {
        var deviceId = await deviceService.EnsureCurrentAsync(cancellationToken).ConfigureAwait(false);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = new UseAppRecord
        {
            AppId = appId,
            SteamId = steamId,
            StartTime = now,
            LastHeartbeat = now,
            DeviceId = deviceId,
            Source = Source,
            UpdatedAt = now
        };
        db.UseAppRecordTable.Add(record);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Presence session started for app {AppId}", appId);
        return record.Id;
    }

    private async Task<bool> BeatAsync(int recordId, int now, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.UseAppRecordTable
            .Where(record => record.Id == recordId && record.EndTime == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(record => record.LastHeartbeat, now), cancellationToken)
            .ConfigureAwait(false) > 0;
    }

    private async Task CloseAsync(OpenSession open, int end, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await db.UseAppRecordTable.FirstOrDefaultAsync(item => item.Id == open.RecordId && item.EndTime == null, cancellationToken).ConfigureAwait(false);
        if (record == null) return;
        end = Math.Max(end, record.StartTime);
        record.EndTime = end;
        record.LastHeartbeat = end;
        record.Duration = end - record.StartTime;
        record.EndReason = EndReason;
        record.UpdatedAt = (int)timeProvider.GetUtcNow().ToUnixTimeSeconds();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await PresenceSessionReconciler.ReconcileAsync(db, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var now = (int)timeProvider.GetUtcNow().ToUnixTimeSeconds();
            foreach (var open in _open.Values)
            {
                try
                {
                    await CloseAsync(open, now, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to close a presence session on shutdown");
                }
            }
            _open.Clear();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private sealed record OpenSession(int RecordId, string SteamId, int AppId, int LastBeat);
}

/// <summary>
/// 推算会话和本机记录的会话（auto / imported / manual）在时间上重叠时，以本机为准，删掉推算的那条。
/// 每台设备收到同步变更时都跑一遍，判定是确定的，各设备删的是同一条，删除经同步传播。
/// </summary>
internal sealed class PresenceSessionReconciler(
    IDbContextFactory<AppDbContext> dbContextFactory,
    ILogger<PresenceSessionReconciler> logger) : IEventHandler<SyncChangesApplied>, IEventHandler<UsageSessionEnded>
{
    internal const string Sql = """
        DELETE FROM use_app_record
        WHERE source = 'presence'
          AND EXISTS (
            SELECT 1 FROM use_app_record other
            WHERE other.source <> 'presence'
              AND other.steam_id = use_app_record.steam_id
              AND other.app_id = use_app_record.app_id
              AND other.start_time < COALESCE(use_app_record.end_time, use_app_record.last_heartbeat, use_app_record.start_time + 1)
              AND COALESCE(other.end_time, other.last_heartbeat, other.start_time + 1) > use_app_record.start_time)
        """;

    public async Task HandleAsync(SyncChangesApplied message, CancellationToken cancellationToken)
    {
        if (!message.Tables.Contains("use_app_record")) return;
        await RunAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task HandleAsync(UsageSessionEnded message, CancellationToken cancellationToken) => RunAsync(cancellationToken);

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await ReconcileAsync(db, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Failed to reconcile presence sessions");
        }
    }

    internal static async Task<int> ReconcileAsync(AppDbContext db, CancellationToken cancellationToken)
        => await db.Database.ExecuteSqlRawAsync(Sql, cancellationToken).ConfigureAwait(false);
}
