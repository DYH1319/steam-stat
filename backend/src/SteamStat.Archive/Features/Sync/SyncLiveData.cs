using System.Text.Json;
using ElectronNet.Hosting;
using Microsoft.Data.Sqlite;
using SteamStat.Contracts.Ipc;
using SteamStat.Core.Features.Friends;
using SteamStat.Core.Steam.Session;

namespace ElectronNet.Features.Sync;

internal static class SyncLiveData
{
    private const int LeaseSeconds = 180;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static async Task CaptureSessionsAsync(SqliteConnection connection, string device, long now, CancellationToken cancellationToken)
    {
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO sync_live_session (session_uid, device_id, steam_id, app_id, start_time, last_heartbeat, idle_duration, ended)
            SELECT sync_uid, $device, steam_id, app_id, start_time, COALESCE(last_heartbeat, start_time), idle_duration, 0
            FROM use_app_record
            WHERE end_time IS NULL AND sync_uid IS NOT NULL AND (device_id = $device OR device_id IS NULL)
              AND COALESCE(source, '') <> 'presence'
              AND COALESCE(last_heartbeat, start_time) >= $cutoff
            ON CONFLICT (session_uid) DO UPDATE SET last_heartbeat = excluded.last_heartbeat,
                idle_duration = excluded.idle_duration, ended = 0
            WHERE excluded.last_heartbeat >= sync_live_session.last_heartbeat + 20 OR sync_live_session.ended = 1;

            UPDATE sync_live_session SET ended = 1
            WHERE device_id = $device AND ended = 0 AND NOT EXISTS (
                SELECT 1 FROM use_app_record r WHERE r.sync_uid = sync_live_session.session_uid AND r.end_time IS NULL
                  AND COALESCE(r.last_heartbeat, r.start_time) >= $cutoff
            );
            DELETE FROM sync_live_session WHERE last_heartbeat < $discard;
            """;
        command.Parameters.AddWithValue("$device", device);
        command.Parameters.AddWithValue("$cutoff", now - LeaseSeconds);
        command.Parameters.AddWithValue("$discard", now - 24 * 3600);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<CurrentSessionDto>> ReadSessionsAsync(SqliteConnection connection, long now, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT l.app_id, l.steam_id, l.start_time, l.last_heartbeat, l.idle_duration, a.name, d.name, l.device_id
            FROM sync_live_session l
            LEFT JOIN steam_app a ON a.app_id = l.app_id
            LEFT JOIN device d ON d.id = l.device_id
            WHERE (SELECT enabled FROM sync_control WHERE id = 1) = 1
              AND COALESCE(d.is_current, 0) = 0 AND l.ended = 0 AND l.last_heartbeat BETWEEN $cutoff AND $future
              AND NOT EXISTS (SELECT 1 FROM use_app_record r WHERE r.sync_uid = l.session_uid)
            ORDER BY l.start_time, l.device_id
            """;
        command.Parameters.AddWithValue("$cutoff", now - LeaseSeconds);
        command.Parameters.AddWithValue("$future", now + LeaseSeconds);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<CurrentSessionDto>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            result.Add(new CurrentSessionDto
            {
                AppId = reader.GetInt32(0), SteamId = reader.GetString(1), StartTime = reader.GetInt32(2),
                LastHeartbeat = reader.GetInt32(3), IdleDuration = reader.GetInt32(4),
                AppName = reader.IsDBNull(5) ? null : reader.GetString(5),
                DeviceName = reader.IsDBNull(6) ? reader.GetString(7) : reader.GetString(6),
                DeviceId = reader.GetString(7)
            });
        return result;
    }

    internal static async Task CaptureFriendsAsync(SqliteConnection connection, SteamFriendsService friends,
        ISteamSessionManager sessions, string device, long now, CancellationToken cancellationToken)
    {
        var loggedIn = sessions.GetLoggedInUsers().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (loggedIn.Count == 0) return;
        var result = IpcDtoMapper.ToDto(await friends.GetFriendsSnapshotAsync(cancellationToken).ConfigureAwait(false));
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO sync_friend_snapshot (account_id, device_id, observed_at, payload) VALUES ($id, $device, $now, $payload)
            ON CONFLICT (account_id, device_id) DO UPDATE SET observed_at = excluded.observed_at, payload = excluded.payload
            WHERE excluded.observed_at >= sync_friend_snapshot.observed_at + 90 OR excluded.payload <> sync_friend_snapshot.payload
            """;
        command.Parameters.AddWithValue("$device", device);
        command.Parameters.AddWithValue("$now", now);
        var id = command.Parameters.Add("$id", SqliteType.Text);
        var payload = command.Parameters.Add("$payload", SqliteType.Text);
        foreach (var account in result.Accounts.Where(account => loggedIn.Contains(account.AccountName)))
        {
            id.Value = account.CurrentUser.SteamId;
            payload.Value = JsonSerializer.Serialize(account, Json);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<SteamFriendsResultDto> MergeFriendsAsync(SqliteConnection connection, SteamFriendsResultDto local,
        IReadOnlyList<string> loggedIn, long now, CancellationToken cancellationToken)
    {
        var accounts = local.Accounts.ToDictionary(account => account.AccountName, StringComparer.OrdinalIgnoreCase);
        var live = loggedIn.ToHashSet(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT f.payload, f.observed_at FROM sync_friend_snapshot f LEFT JOIN device d ON d.id = f.device_id
            WHERE (SELECT enabled FROM sync_control WHERE id = 1) = 1 AND COALESCE(d.is_current, 0) = 0
              AND f.observed_at <= $future
            ORDER BY f.observed_at DESC, f.device_id
            """;
        command.Parameters.AddWithValue("$future", now + LeaseSeconds);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            SteamFriendsDataDto? remote;
            try { remote = JsonSerializer.Deserialize<SteamFriendsDataDto>(reader.GetString(0), Json); }
            catch (JsonException) { continue; }
            if (remote is null || live.Contains(remote.AccountName) || !chosen.Add(remote.AccountName)) continue;
            if (accounts.TryGetValue(remote.AccountName, out var current) && current.LastUpdateTime > remote.LastUpdateTime) continue;
            var expires = reader.GetInt64(1) + LeaseSeconds;
            remote = remote with { SyncExpiresAt = expires };
            if (expires <= now)
            {
                remote = remote with { CurrentUser = Offline(remote.CurrentUser), Friends = remote.Friends.Select(Offline).ToArray() };
            }
            accounts[remote.AccountName] = remote;
        }
        return local with
        {
            Accounts = accounts.Values.ToList(),
            Status = local.Status == "failure" && accounts.Count > 0 ? "partial" : local.Status
        };
    }

    private static SteamFriendDto Offline(SteamFriendDto friend)
        => friend with { PersonaState = 0, PersonaStateFlags = 0, GameName = "", GameId = "", RichPresence = "" };
}
