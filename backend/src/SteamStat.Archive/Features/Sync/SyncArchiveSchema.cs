using ElectronNet.Persistence;
using Microsoft.Data.Sqlite;

namespace ElectronNet.Features.Sync;

internal static class SyncArchiveSchema
{
    internal static Task EnsureTablesAsync(SqliteConnection connection, CancellationToken cancellationToken)
        => SqliteSchema.ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS sync_saved_view (view_id TEXT NOT NULL PRIMARY KEY, payload TEXT);
            CREATE TABLE IF NOT EXISTS sync_saved_view_import (id INTEGER PRIMARY KEY CHECK (id = 1));
            CREATE TABLE IF NOT EXISTS sync_together (
                session_uid TEXT NOT NULL, friend_steam_id TEXT NOT NULL,
                start_time INTEGER NOT NULL, end_time INTEGER NOT NULL,
                seconds INTEGER NOT NULL, confirmed_seconds INTEGER NOT NULL,
                PRIMARY KEY (session_uid, friend_steam_id)
            );
            CREATE TABLE IF NOT EXISTS sync_archive_revision (id INTEGER PRIMARY KEY CHECK (id = 1));
            CREATE TABLE IF NOT EXISTS sync_expanded_archive (id INTEGER PRIMARY KEY CHECK (id = 1));
            CREATE TABLE IF NOT EXISTS sync_live_session (
                session_uid TEXT NOT NULL PRIMARY KEY, device_id TEXT NOT NULL, steam_id TEXT NOT NULL, app_id INTEGER NOT NULL,
                start_time INTEGER NOT NULL, last_heartbeat INTEGER NOT NULL, idle_duration INTEGER NOT NULL, ended INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS sync_live_session_active ON sync_live_session (device_id, ended, last_heartbeat);
            CREATE TABLE IF NOT EXISTS sync_import_batch (
                device_id TEXT NOT NULL, batch_id INTEGER NOT NULL, file_name TEXT NOT NULL, created_at INTEGER NOT NULL,
                row_count INTEGER NOT NULL, reverted INTEGER NOT NULL, PRIMARY KEY (device_id, batch_id)
            );
            CREATE TABLE IF NOT EXISTS sync_friend_snapshot (
                account_id TEXT NOT NULL, device_id TEXT NOT NULL, observed_at INTEGER NOT NULL, payload TEXT NOT NULL,
                PRIMARY KEY (account_id, device_id)
            );

            """, cancellationToken);

    // 旧客户端跳过未知表但会推进游标。升级后重新读取仍保留的段，并让现有历史进入快照。
    internal static async Task UpgradeAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        if (await SqliteSchema.ScalarLongAsync(connection, "SELECT COUNT(*) FROM sync_expanded_archive", cancellationToken).ConfigureAwait(false) != 0)
            return;
        if (await SqliteSchema.ScalarLongAsync(connection, "SELECT COUNT(*) FROM sync_archive_revision", cancellationToken).ConfigureAwait(false) == 0)
            await CaptureTogetherAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM sync_cursor;
            UPDATE sync_control SET full_export_done = 0 WHERE id = 1;
            INSERT OR IGNORE INTO sync_archive_revision (id) VALUES (1);
            INSERT OR IGNORE INTO sync_expanded_archive (id) VALUES (1);
            DELETE FROM sync_outbox WHERE table_name = 'sync_preference';
            DELETE FROM sync_version WHERE table_name = 'sync_preference';
            """;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal const string TogetherColumns = "session_uid, friend_steam_id, start_time, end_time, seconds, confirmed_seconds";
    internal const string MergeTogether = """
        ON CONFLICT (session_uid, friend_steam_id) DO UPDATE SET
            start_time = excluded.start_time, end_time = excluded.end_time,
            seconds = excluded.seconds, confirmed_seconds = excluded.confirmed_seconds
        WHERE (excluded.confirmed_seconds, excluded.seconds, -excluded.start_time, excluded.end_time)
            > (sync_together.confirmed_seconds, sync_together.seconds, -sync_together.start_time, sync_together.end_time)
        """;

    internal static async Task EnsureTogetherTriggerAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        if (!await SqliteSchema.TableExistsAsync(connection, "together_record", cancellationToken).ConfigureAwait(false))
            return;
        await SqliteSchema.ExecuteAsync(connection, $"""
            CREATE TRIGGER IF NOT EXISTS {SyncSchema.TriggerPrefix}together_capture AFTER INSERT ON together_record
            BEGIN
                INSERT INTO sync_together ({TogetherColumns})
                SELECT s.sync_uid, NEW.friend_steam_id, NEW.start_time, NEW.end_time, NEW.seconds, NEW.confirmed_seconds
                FROM use_app_record s WHERE s.id = NEW.session_id AND s.sync_uid IS NOT NULL AND s.end_time IS NOT NULL
                {MergeTogether};
            END
            """, cancellationToken).ConfigureAwait(false);
    }

    private static async Task CaptureTogetherAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        if (!await SqliteSchema.TableExistsAsync(connection, "together_record", cancellationToken).ConfigureAwait(false))
            return;
        // 本机能重新观察到更多证据时才替换已有记录。观测过期或被清理时保留已同步的证据。
        await SqliteSchema.ExecuteAsync(connection, $"""
            INSERT INTO sync_together ({TogetherColumns})
            SELECT s.sync_uid, t.friend_steam_id, t.start_time, t.end_time, t.seconds, t.confirmed_seconds
            FROM together_record t JOIN use_app_record s ON s.id = t.session_id
            WHERE s.sync_uid IS NOT NULL AND s.end_time IS NOT NULL
            {MergeTogether}
            """, cancellationToken).ConfigureAwait(false);
    }
}
