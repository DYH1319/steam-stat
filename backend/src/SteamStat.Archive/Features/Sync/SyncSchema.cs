using ElectronNet.Persistence;
using Microsoft.Data.Sqlite;

namespace ElectronNet.Features.Sync;

internal enum SyncApplyMode
{
    /// <summary>按同步键整行 upsert。</summary>
    Normal,
    /// <summary>设备表：只补充 / 改名，永远不改本机的 is_current。</summary>
    Device,
    /// <summary>应用元数据：只写名称、类型、开发商等，不碰安装状态；不用空值覆盖已有值。</summary>
    AppMetadata,
    /// <summary>资料变化：同一变化可能被多台设备各记一条，相近时间（±1 天）的相同变化视为同一条。</summary>
    ProfileHistory,
    /// <summary>
    /// 好友档案的事件：服务端和桌面端交接采集的几十秒里可能各记一条，相近时间（±2 分钟）的同一变化视为同一条。
    /// </summary>
    FriendRecord,
    WeeklyIssue,
    Together,
    RecordingMedia,
    Screenshot
}

/// <summary>
/// 一张参与同步的表。KeyColumns 为 ["sync_uid"] 时按全局唯一 ID 合并（事件类数据：会话、资料变化），
/// 否则按自然键合并（成就、游戏库等每个账号 + 应用只有一条的数据）。
/// 列名都是代码常量，可以直接拼进 SQL。
/// </summary>
internal sealed record SyncTableSpec(
    string Table,
    IReadOnlyList<string> KeyColumns,
    IReadOnlyList<string> Columns,
    bool PropagateDeletes,
    SyncApplyMode Mode = SyncApplyMode.Normal,
    /// <summary>只有满足条件的行才同步（例如只同步已结束的会话）。用 {row} 代表行别名。</summary>
    string? CaptureFilter = null,
    /// <summary>只有这些列变化才记为更新（默认为全部同步列）。</summary>
    IReadOnlyList<string>? ChangeColumns = null)
{
    internal bool IsUid => KeyColumns is ["sync_uid"];

    internal string KeyExpression(string alias)
        => IsUid ? $"{alias}.sync_uid" : $"json_array({string.Join(", ", KeyColumns.Select(column => $"{alias}.{column}"))})";

    internal string? Filter(string alias) => CaptureFilter?.Replace("{row}", alias, StringComparison.Ordinal);
}

/// <summary>
/// 同步已结束的会话、正在游玩的设备状态、好友快照、用户档案及已发布周刊。
/// 应用设置、登录凭证、设备本地路径和媒体文件不参与同步。
/// 触发器在运行时幂等安装（不放进 EF 迁移）：以后的迁移若重建了某张表，下次启动会自动补回。
/// </summary>
internal static class SyncSchema
{
    internal const string TriggerPrefix = "sync_v1_";

    internal static readonly IReadOnlyList<SyncTableSpec> Tables =
    [
        new("device", ["id"], ["id", "name", "created_at"], PropagateDeletes: false, SyncApplyMode.Device, ChangeColumns: ["name"]),
        new("steam_app", ["app_id"],
            ["app_id", "name", "name_localized", "type", "developer", "publisher", "steam_release_date", "is_free_app"],
            PropagateDeletes: false, SyncApplyMode.AppMetadata),
        new("use_app_record", ["sync_uid"],
            ["sync_uid", "app_id", "steam_id", "start_time", "end_time", "duration", "last_heartbeat", "idle_duration",
             "foreground_duration", "device_id", "source", "end_reason", "note", "tags", "auto_tags", "build_id", "updated_at"],
            PropagateDeletes: true, CaptureFilter: "{row}.end_time IS NOT NULL",
            ChangeColumns: ["app_id", "steam_id", "start_time", "end_time", "duration", "idle_duration", "foreground_duration",
                            "device_id", "source", "end_reason", "note", "tags", "auto_tags", "build_id", "updated_at", "sync_uid"]),
        new("sync_saved_view", ["view_id"], ["view_id", "payload"], PropagateDeletes: false),
        new("weekly_issue", ["kind", "issue_key"],
            ["kind", "issue_key", "number", "from_day", "to_day", "generated_at", "backfilled", "payload", "read_at"],
            PropagateDeletes: false, SyncApplyMode.WeeklyIssue),
        new("sync_together", ["session_uid", "friend_steam_id"],
            ["session_uid", "friend_steam_id", "start_time", "end_time", "seconds", "confirmed_seconds"],
            PropagateDeletes: false, SyncApplyMode.Together),
        new("achievement_unlock_archive", ["account_name", "app_id", "internal_name"],
            ["account_name", "steam_id", "app_id", "internal_name", "name", "description", "icon", "hidden", "global_percent", "unlock_time", "recorded_at", "group_id", "archived", "first_global_percent", "first_percent_at"],
            PropagateDeletes: false,
            ChangeColumns: ["steam_id", "name", "description", "icon", "hidden", "unlock_time", "group_id", "archived", "first_percent_at"]),
        new("achievement_game_archive", ["account_name", "app_id"],
            ["account_name", "steam_id", "app_id", "app_name", "total", "unlocked", "progress_total", "progress_unlocked", "all_total", "all_unlocked", "synced_at"],
            PropagateDeletes: false,
            ChangeColumns: ["steam_id", "app_name", "total", "unlocked", "progress_total", "progress_unlocked", "all_total", "all_unlocked"]),
        new("achievement_set_archive", ["account_name", "app_id", "group_id"],
            ["account_name", "steam_id", "app_id", "group_id", "name", "dlc_app_id", "archived", "counted", "owned", "total", "unlocked", "all_total", "completed", "completed_at", "synced_at"],
            PropagateDeletes: false,
            ChangeColumns: ["name", "dlc_app_id", "archived", "counted", "owned", "total", "unlocked", "all_total", "completed", "completed_at"]),
        new("achievement_schema_change", ["app_id", "internal_name", "kind", "schema_hash"],
            ["app_id", "schema_hash", "internal_name", "name", "kind", "old_value", "new_value", "detected_at"],
            PropagateDeletes: false,
            ChangeColumns: ["name"]),
        new("achievement_target", ["account_name", "app_id", "internal_name"],
            ["account_name", "app_id", "app_name", "internal_name", "name", "description", "icon", "note", "created_at"],
            PropagateDeletes: true),
        new("library_acquisition", ["account_name", "package_id", "app_id"],
            ["account_name", "app_id", "package_id", "acquired_at"], PropagateDeletes: false),
        new("library_game_meta", ["account_name", "app_id"],
            ["account_name", "app_id", "status", "completed_at", "rating", "price", "currency", "note", "updated_at"],
            PropagateDeletes: true),
        new("game_journey", ["app_id"],
            ["app_id", "started_at", "goal_kind", "goal_hours", "goal_achievement_percent", "goal_note", "milestones", "completion_level",
             "shelved_reason", "resume_at", "resume_note", "queue_order", "review_scores", "review_summary", "recommend", "would_replay", "updated_at"],
            PropagateDeletes: true),
        new("game_journal", ["sync_uid"],
            ["sync_uid", "app_id", "kind", "body", "spoiler", "mood", "created_at", "updated_at"],
            PropagateDeletes: true),
        new("game_playthrough", ["sync_uid"],
            ["sync_uid", "app_id", "label", "started_at", "ended_at", "outcome", "completion_level", "playtime_minutes", "rating", "note", "created_at", "updated_at"],
            PropagateDeletes: true),
        new("game_tag", ["sync_uid"],
            ["sync_uid", "name", "color", "icon", "sort_order", "created_at", "updated_at"],
            PropagateDeletes: true),
        new("game_tag_link", ["tag_uid", "app_id"],
            ["tag_uid", "app_id", "created_at"],
            PropagateDeletes: true),
        new("play_plan", ["sync_uid"],
            ["sync_uid", "app_id", "title", "kind", "start_day", "end_day", "bucket", "estimated_minutes", "status", "note", "created_at", "updated_at"],
            PropagateDeletes: true),
        new("play_challenge", ["sync_uid"],
            ["sync_uid", "year", "kind", "target", "title", "created_at", "updated_at"],
            PropagateDeletes: true),
        new("profile_history", ["sync_uid"],
            ["sync_uid", "steam_id", "field", "value", "previous_value", "observed_at", "source"],
            PropagateDeletes: false, SyncApplyMode.ProfileHistory),
        new("playtime_snapshot", ["steam_id", "app_id", "playtime_minutes", "source"],
            ["steam_id", "app_id", "playtime_minutes", "source", "first_observed_at", "last_observed_at", "last_played_at"],
            PropagateDeletes: false),
        new("wishlist_record", ["steam_id", "app_id", "added_at"],
            ["steam_id", "app_id", "added_at", "first_seen_at", "removed_at", "priority"],
            PropagateDeletes: false,
            ChangeColumns: ["removed_at", "priority"]),
        new("purchase_record", ["steam_id", "row_key"],
            ["steam_id", "row_key", "date", "kind", "type_text", "total_cents", "currency", "wallet_change_cents", "payment_method", "refunded", "items", "first_seen_at"],
            PropagateDeletes: false,
            ChangeColumns: ["kind", "total_cents", "refunded", "items"]),
        new("community_review", ["steam_id", "review_id"],
            ["steam_id", "review_id", "app_id", "recommended", "hours_total", "hours_at_review", "posted_at", "edited_at", "text", "helpful", "funny", "first_seen_at", "last_seen_at", "missing_since"],
            PropagateDeletes: false,
            ChangeColumns: ["recommended", "edited_at", "text", "missing_since"]),
        new("life_event", ["sync_uid"],
            ["sync_uid", "title", "note", "kind", "start_day", "end_day", "boundary", "created_at", "updated_at"],
            PropagateDeletes: true),
        new("time_capsule", ["sync_uid"],
            ["sync_uid", "label", "message", "created_at", "open_at", "app_id", "ready_at", "opened_at", "context", "updated_at"],
            PropagateDeletes: true),
        new("community_file", ["steam_id", "kind", "published_file_id"],
            ["steam_id", "kind", "published_file_id", "app_id", "title", "description", "author", "preview_url", "first_seen_at", "last_seen_at", "missing_since"],
            PropagateDeletes: false,
            ChangeColumns: ["title", "description", "missing_since"]),
        // 好友档案：事件类按同步 ID 合并，追踪名单和每位好友一行的数据按自然键合并
        new("friend_tracking", ["account_name", "friend_steam_id"],
            ["account_name", "friend_steam_id", "created_at"],
            PropagateDeletes: true),
        new("friend_status_record", ["sync_uid"],
            ["sync_uid", "account_name", "friend_steam_id", "friend_persona_name", "change_type", "previous_value", "current_value", "timestamp"],
            PropagateDeletes: true, SyncApplyMode.FriendRecord),
        new("rich_presence_record", ["sync_uid"],
            ["sync_uid", "account_name", "steam_id", "is_self", "app_id", "raw_values", "display_text", "source", "observed_at"],
            PropagateDeletes: true, SyncApplyMode.FriendRecord),
        new("presence_group_record", ["sync_uid"],
            ["sync_uid", "account_name", "steam_id", "is_self", "app_id", "kind", "group_key", "observed_at"],
            PropagateDeletes: true, SyncApplyMode.FriendRecord),
        new("friend_observation_window", ["sync_uid"],
            ["sync_uid", "account_name", "started_at", "ended_at"],
            PropagateDeletes: true),
        new("friend_since", ["account_name", "friend_steam_id"],
            ["account_name", "friend_steam_id", "friend_since", "observed_at"],
            PropagateDeletes: false,
            ChangeColumns: ["friend_since"]),
        new("friend_library_item", ["steam_id", "app_id"],
            ["steam_id", "app_id", "first_seen_at", "is_baseline", "removed_at"],
            PropagateDeletes: false,
            ChangeColumns: ["is_baseline", "removed_at"]),
        new("friend_achievement_progress", ["sync_uid"],
            ["sync_uid", "steam_id", "app_id", "unlocked", "total", "observed_at"],
            PropagateDeletes: true),
        new("sync_live_session", ["session_uid"],
            ["session_uid", "device_id", "steam_id", "app_id", "start_time", "last_heartbeat", "idle_duration", "ended"],
            PropagateDeletes: false),
        new("sync_friend_snapshot", ["account_id", "device_id"],
            ["account_id", "device_id", "observed_at", "payload"],
            PropagateDeletes: false),
        new("friend_playtime_snapshot", ["steam_id", "app_id", "observed_at"],
            ["steam_id", "app_id", "observed_at", "playtime_minutes"],
            PropagateDeletes: false),
        new("family_member", ["family_group_id", "steam_id"],
            ["family_group_id", "steam_id", "name", "role", "joined_at", "former", "updated_at"],
            PropagateDeletes: false),
        new("family_playtime", ["family_group_id", "steam_id", "app_id", "by_owner"],
            ["family_group_id", "steam_id", "app_id", "by_owner", "first_played", "latest_played", "seconds", "updated_at"],
            PropagateDeletes: false),
        new("community_comment", ["steam_id", "comment_id"],
            ["steam_id", "comment_id", "author_steam_id", "author_name", "posted_at", "text", "first_seen_at",
             "last_seen_at", "missing_since"],
            PropagateDeletes: false, ChangeColumns: ["author_steam_id", "author_name", "posted_at", "text", "missing_since"]),
        new("exchange_card", ["sender_steam_id", "generated_at"],
            ["sender_steam_id", "generated_at", "sender_name", "year", "imported_at", "payload"],
            PropagateDeletes: true),
        new("year_in_review", ["steam_id", "year"],
            ["steam_id", "year", "fetched_at", "result", "payload"],
            PropagateDeletes: false),
        new("cloud_save_trace", ["steam_id", "app_id", "file_key", "written_at"],
            ["steam_id", "app_id", "file_key", "written_at", "observed_at"],
            PropagateDeletes: false),
        new("platform_playtime", ["steam_id", "app_id", "observed_at"],
            ["steam_id", "app_id", "observed_at", "windows_minutes", "mac_minutes", "linux_minutes", "deck_minutes",
             "disconnected_minutes", "first_played", "last_played", "first_windows", "first_mac", "first_linux",
             "first_deck", "last_windows", "last_mac", "last_linux", "last_deck"],
            PropagateDeletes: false),
        new("app_build_history", ["app_id", "build_id", "observed_at"],
            ["app_id", "build_id", "observed_at", "is_baseline"],
            PropagateDeletes: false),
        new("app_install_event", ["app_id", "kind", "observed_at"],
            ["app_id", "kind", "observed_at", "size_on_disk", "build_id"],
            PropagateDeletes: false),
        new("app_artifact_event", ["app_id", "kind", "observed_at"],
            ["app_id", "kind", "observed_at", "before_value", "after_value"],
            PropagateDeletes: false),
        new("app_player_count", ["app_id", "day"],
            ["app_id", "day", "peak", "low", "samples"],
            PropagateDeletes: false),
        new("app_store_status", ["app_id"],
            ["app_id", "visible", "purchasable", "is_free", "price_cents", "review_count", "review_percent", "franchise",
             "release_date", "delisted_at", "tag_ids", "category_ids", "checked_at"],
            PropagateDeletes: false),
        new("store_page_snapshot", ["app_id", "captured_at", "fingerprint"],
            ["app_id", "captured_at", "fingerprint", "facts"],
            PropagateDeletes: false),
        new("recording_timeline", ["account_id", "timeline_id"],
            ["account_id", "timeline_id", "steam_id", "app_id", "started_at", "duration_ms", "markers", "indexed_at"],
            PropagateDeletes: false),
        new("recording_media", ["account_id", "media_id"],
            ["account_id", "media_id", "steam_id", "kind", "app_id", "started_at", "duration_ms", "size_bytes", "name",
             "timeline_ids", "markers", "indexed_at", "missing_since"],
            PropagateDeletes: false, SyncApplyMode.RecordingMedia),
        new("screenshot_archive", ["account_id", "app_id", "file_name"],
            ["account_id", "app_id", "file_name", "steam_id", "taken_at", "file_size", "width", "height", "caption", "indexed_at", "palette"],
            PropagateDeletes: false, SyncApplyMode.Screenshot, ChangeColumns: ["taken_at", "file_size", "width", "height", "caption", "palette"]),
        new("sync_import_batch", ["device_id", "batch_id"],
            ["device_id", "batch_id", "file_name", "created_at", "row_count", "reverted"], PropagateDeletes: false),
        // Nintendo：账号（不含登录凭证和本机读取状态）、名称封面、累计值、平台期、日级时长；nintendo_credential 永远不同步
        new("nintendo_account", ["na_id"],
            ["na_id", "nickname", "icon_url", "country", "mine", "linked_at"],
            PropagateDeletes: true),
        new("nintendo_title", ["title_id", "platform"],
            ["title_id", "platform", "name", "image_url", "updated_at"],
            PropagateDeletes: false),
        new("nintendo_title_total", ["na_id", "title_id", "platform"],
            ["na_id", "title_id", "platform", "total_minutes", "total_days", "first_played_at", "last_played_at", "updated_at"],
            PropagateDeletes: true),
        new("nintendo_playtime_snapshot", ["na_id", "title_id", "platform", "total_minutes"],
            ["na_id", "title_id", "platform", "total_minutes", "first_observed_at", "last_observed_at", "last_played_at"],
            PropagateDeletes: true),
        new("nintendo_daily_playtime", ["na_id", "played_day", "title_id", "platform"],
            ["na_id", "played_day", "title_id", "platform", "minutes", "observed_at"],
            PropagateDeletes: true,
            ChangeColumns: ["minutes"])
    ];

    internal static readonly IReadOnlyDictionary<string, SyncTableSpec> ByName = Tables.ToDictionary(spec => spec.Table, StringComparer.Ordinal);

    private const string Guard = "(SELECT enabled = 1 AND applying = 0 FROM sync_control WHERE id = 1)";
    private const string NowMs = "CAST(ROUND((julianday('now') - 2440587.5) * 86400000) AS INTEGER)";

    /// <summary>安装（缺失时）全部触发器；表不存在时跳过（例如尚未迁移的旧库）。</summary>
    internal static async Task EnsureTriggersAsync(SqliteConnection connection, CancellationToken cancellationToken = default)
    {
        if (!await SqliteSchema.TableExistsAsync(connection, "sync_control", cancellationToken).ConfigureAwait(false)) return;
        await SyncArchiveSchema.EnsureTablesAsync(connection, cancellationToken).ConfigureAwait(false);
        await DropStaleUpdateTriggersAsync(connection, cancellationToken).ConfigureAwait(false);
        foreach (var statement in TriggerStatements())
        {
            var table = statement.Table;
            if (!await SqliteSchema.TableExistsAsync(connection, table, cancellationToken).ConfigureAwait(false)) continue;
            await SqliteSchema.ExecuteAsync(connection, statement.Sql, cancellationToken).ConfigureAwait(false);
        }

        // 触发器安装之前（或某次迁移重建表、触发器暂时缺失期间）插入的行补齐同步 ID
        foreach (var spec in Tables.Where(spec => spec.IsUid))
        {
            if (!await SqliteSchema.TableExistsAsync(connection, spec.Table, cancellationToken).ConfigureAwait(false)) continue;
            await SqliteSchema.ExecuteAsync(connection,
                $"UPDATE {spec.Table} SET sync_uid = lower(hex(randomblob(16))) WHERE sync_uid IS NULL", cancellationToken).ConfigureAwait(false);
        }
        await SyncArchiveSchema.EnsureTogetherTriggerAsync(connection, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 删除全部同步触发器。迁移重建表之前必须先做：触发器的 WHEN 子句引用 sync_control、正文写 sync_outbox，
    /// EF 重建这些表时先 DROP 再 RENAME，SQLite 重新校验发现触发器引用的表不存在会让整个迁移失败
    /// （与语义视图同一类问题）。触发器在迁移之后由 EnsureTriggersAsync 重新安装。
    /// </summary>
    internal static async Task DropTriggersAsync(SqliteConnection connection, CancellationToken cancellationToken = default)
    {
        var names = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT name FROM sqlite_master WHERE type = 'trigger' AND name LIKE '{TriggerPrefix}%'";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                names.Add(reader.GetString(0));
        }

        foreach (var name in names)
            await SqliteSchema.ExecuteAsync(connection, $"DROP TRIGGER {name}", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 更新触发器写死了列名，表加列后旧版本还在，新列的变化不会同步，要重建。
    /// 这里每次打开连接都会运行，所以只删确实过期的：无条件重建既抢写锁，又会留下没有触发器的窗口。
    /// </summary>
    private static async Task DropStaleUpdateTriggersAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var installed = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT name, sql FROM sqlite_master WHERE type = 'trigger' AND name LIKE '{TriggerPrefix}%'";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                installed[reader.GetString(0)] = reader.GetString(1);
        }
        foreach (var spec in Tables)
        {
            var name = $"{TriggerPrefix}{spec.Table}_au";
            if (!installed.TryGetValue(name, out var sql)) continue;
            var columns = spec.ChangeColumns ?? spec.Columns;
            if (columns.All(column => sql.Contains($"NEW.{column} IS NOT OLD.{column}", StringComparison.Ordinal))) continue;
            await SqliteSchema.ExecuteAsync(connection, $"DROP TRIGGER {name}", cancellationToken).ConfigureAwait(false);
        }
    }

    internal static IEnumerable<(string Table, string Sql)> TriggerStatements()
    {
        foreach (var spec in Tables)
        {
            var t = spec.Table;
            if (spec.IsUid)
            {
                // 插入时生成全局唯一 ID（与是否启用同步无关，远端写入的行自带 ID 不会触发）
                yield return (t, $"""
                    CREATE TRIGGER IF NOT EXISTS {TriggerPrefix}{t}_uid AFTER INSERT ON {t}
                    WHEN NEW.sync_uid IS NULL
                    BEGIN
                      UPDATE {t} SET sync_uid = lower(hex(randomblob(16))) WHERE rowid = NEW.rowid;
                    END
                    """);
            }

            var insertFilter = spec.Filter("NEW") is { } nf ? $" AND {nf}" : string.Empty;
            yield return (t, $"""
                CREATE TRIGGER IF NOT EXISTS {TriggerPrefix}{t}_ai AFTER INSERT ON {t}
                WHEN {Guard}{insertFilter}
                BEGIN
                  INSERT INTO sync_outbox (table_name, row_id, sync_key, op, changed_at) VALUES ('{t}', NEW.rowid, NULL, 'upsert', {NowMs});
                END
                """);

            var changeColumns = spec.ChangeColumns ?? spec.Columns;
            var changed = string.Join(" OR ", changeColumns.Select(column => $"NEW.{column} IS NOT OLD.{column}"));
            yield return (t, $"""
                CREATE TRIGGER IF NOT EXISTS {TriggerPrefix}{t}_au AFTER UPDATE ON {t}
                WHEN {Guard}{insertFilter} AND ({changed})
                BEGIN
                  INSERT INTO sync_outbox (table_name, row_id, sync_key, op, changed_at) VALUES ('{t}', NEW.rowid, NULL, 'upsert', {NowMs});
                END
                """);

            if (spec.PropagateDeletes)
            {
                var deleteFilter = spec.Filter("OLD") is { } of ? $" AND {of}" : string.Empty;
                yield return (t, $"""
                    CREATE TRIGGER IF NOT EXISTS {TriggerPrefix}{t}_ad AFTER DELETE ON {t}
                    WHEN {Guard}{deleteFilter}
                    BEGIN
                      INSERT INTO sync_outbox (table_name, row_id, sync_key, op, changed_at) VALUES ('{t}', OLD.rowid, {spec.KeyExpression("OLD")}, 'delete', {NowMs});
                    END
                    """);
            }
        }
    }
}
