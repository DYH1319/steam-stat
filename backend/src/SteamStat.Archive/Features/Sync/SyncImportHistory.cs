using Microsoft.Data.Sqlite;
using SteamStat.Contracts.Ipc;

namespace ElectronNet.Features.Sync;

internal static class SyncImportHistory
{
    internal static async Task CaptureAsync(SqliteConnection connection, string device, CancellationToken cancellationToken)
    {
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO sync_import_batch (device_id, batch_id, file_name, created_at, row_count, reverted)
            SELECT $device, id, file_name, created_at, row_count, 0 FROM session_import_batch;
            UPDATE sync_import_batch SET reverted = 1 WHERE device_id = $device AND reverted = 0
              AND NOT EXISTS (SELECT 1 FROM session_import_batch b WHERE b.id = sync_import_batch.batch_id);
            """;
        command.Parameters.AddWithValue("$device", device);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<SessionImportBatchDto>> MergeAsync(SqliteConnection connection,
        IReadOnlyList<SessionImportBatchDto> local, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT b.rowid, b.file_name, b.created_at, b.row_count, COALESCE(d.name, b.device_id)
            FROM sync_import_batch b LEFT JOIN device d ON d.id = b.device_id
            WHERE (SELECT enabled FROM sync_control WHERE id = 1) = 1
              AND b.reverted = 0 AND COALESCE(d.is_current, 0) = 0
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = local.ToList();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            result.Add(new SessionImportBatchDto
            {
                Id = -reader.GetInt32(0), FileName = reader.GetString(1), CreatedAt = reader.GetInt32(2),
                RowCount = reader.GetInt32(3), RemainingCount = 0, DeviceName = reader.GetString(4)
            });
        return result.OrderByDescending(batch => batch.CreatedAt).ToArray();
    }
}
