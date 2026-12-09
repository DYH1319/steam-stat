using System.Text.Json;
using Microsoft.Data.Sqlite;
using SteamStat.Contracts.Ipc;

namespace ElectronNet.Features.Sync;

internal static class SyncSavedViews
{
    internal static async Task<IReadOnlyList<SyncSavedViewDto>> ListAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT view_id, payload FROM sync_saved_view WHERE payload IS NOT NULL ORDER BY rowid";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var views = new List<SyncSavedViewDto>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            views.Add(new SyncSavedViewDto { Id = reader.GetString(0), Payload = reader.GetString(1) });
        return views;
    }

    internal static async Task<bool> SetAsync(SqliteConnection connection, SyncSavedViewDto view, CancellationToken cancellationToken)
    {
        if (!Valid(view)) return false;
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO sync_saved_view (view_id, payload) VALUES ($id, $payload)
            ON CONFLICT (view_id) DO UPDATE SET payload = excluded.payload WHERE payload IS NOT excluded.payload
            """;
        await WriteAsync(command, view, cancellationToken).ConfigureAwait(false);
        return true;
    }

    internal static async Task<bool> ImportAsync(SqliteConnection connection, IReadOnlyList<SyncSavedViewDto> views, CancellationToken cancellationToken)
    {
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT OR IGNORE INTO sync_saved_view_import (id) VALUES (1)";
        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0) return false;

        command.CommandText = "INSERT OR IGNORE INTO sync_saved_view (view_id, payload) VALUES ($id, $payload)";
        foreach (var view in views)
            if (view.Payload != null && Valid(view)) await WriteAsync(command, view, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return views.Count > 0;
    }

    private static async Task WriteAsync(SqliteCommand command, SyncSavedViewDto view, CancellationToken cancellationToken)
    {
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$id", view.Id);
        command.Parameters.AddWithValue("$payload", (object?)view.Payload ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool Valid(SyncSavedViewDto view)
    {
        if (view.Id.Length is 0 or > 64 || !view.Id.StartsWith('v') || !view.Id.All(char.IsAsciiLetterOrDigit)) return false;
        if (view.Payload == null) return true;
        if (view.Payload.Length is 0 or > 65536) return false;
        try
        {
            using var document = JsonDocument.Parse(view.Payload);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
