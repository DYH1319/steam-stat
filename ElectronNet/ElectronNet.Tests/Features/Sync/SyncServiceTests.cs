using ElectronNet.Features.Semantic;
using ElectronNet.Features.Sync;
using ElectronNet.Hosting;
using ElectronNet.Infrastructure;
using ElectronNet.Models;
using ElectronNet.Persistence;
using ElectronNet.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SteamStat.Contracts.Ipc;
using SteamStat.Core.Environment;
using SteamStat.Core.Events;
using SteamStat.Core.Platform;
using SteamStat.Core.Settings;
using SteamStat.Core.Sync;

namespace ElectronNet.Tests.Features.Sync;

[TestFixture]
public sealed class SyncServiceTests
{
    private const string Passphrase = "correct horse battery staple";
    private string _root = null!;
    private string _shared = null!;
    private readonly List<SyncService> _services = [];

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "steam-stat-sync-e2e", Guid.NewGuid().ToString("N"));
        _shared = Path.Combine(_root, "shared");
        Directory.CreateDirectory(_shared);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var service in _services) service.Dispose();
        _services.Clear();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task TwoDevices_ConvergeOnSessionsArchivesEditsAndDeletes()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        var b = Track(await TestDevice.CreateAsync(Path.Combine(_root, "b"), "device-b"));

        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            db.SteamAppTable.Add(new SteamApp { AppId = 570, Name = "Dota 2", NameLocalizedJson = "{}", Installed = true, InstallDir = "dota" });
            db.UseAppRecordTable.AddRange(
                new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 1000, EndTime = 4600, Duration = 3600, DeviceId = "device-a", Note = "a1" },
                new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 9000, DeviceId = "device-a" }); // 进行中，不同步
            db.AchievementUnlockArchiveTable.Add(new AchievementUnlockArchive { AccountName = "alice", SteamId = "765", AppId = 570, InternalName = "WIN", Name = "Win", UnlockTime = 4000, RecordedAt = 4000 });
            db.LibraryGameMetaTable.Add(new LibraryGameMeta { AccountName = "alice", AppId = 570, Status = "playing", UpdatedAt = 1 });
            db.SteamLoginTokenTable.Add(new SteamLoginToken { AccountName = "alice", AccessToken = "secret", RefreshToken = "secret" });
            await db.SaveChangesAsync();
        }

        // A 创建保险库
        var created = await a.Sync.SetupAsync(Setup(_shared, Passphrase));
        created.Success.Should().BeTrue(created.Error);
        created.CreatedVault.Should().BeTrue();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        File.ReadAllText(Path.Combine(_shared, "steam-stat-sync", "vault.json")).Should().NotContain("secret");

        // B 用错误口令加入失败，用正确口令加入成功
        (await b.Sync.SetupAsync(Setup(_shared, "wrong passphrase"))).Error.Should().Be("wrongPassphrase");
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            db.UseAppRecordTable.Add(new UseAppRecord { AppId = 730, SteamId = "765", StartTime = 2000, EndTime = 2600, Duration = 600, DeviceId = "device-b", Note = "b1" });
            await db.SaveChangesAsync();
        }
        var joined = await b.Sync.SetupAsync(Setup(_shared, Passphrase));
        joined.Success.Should().BeTrue(joined.Error);
        joined.CreatedVault.Should().BeFalse();
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await a.Sync.RunAsync("test")).Should().BeNull();

        foreach (var device in new[] { a, b })
        {
            await using var db = await device.Factory.CreateDbContextAsync();
            (await db.UseAppRecordTable.Where(row => row.EndTime != null).OrderBy(row => row.StartTime).Select(row => row.Note).ToListAsync())
                .Should().Equal("a1", "b1");
            (await db.AchievementUnlockArchiveTable.SingleAsync()).Name.Should().Be("Win");
            (await db.LibraryGameMetaTable.SingleAsync()).Status.Should().Be("playing");
            var devices = await db.DeviceTable.ToListAsync();
            devices.Should().HaveCount(2);
            devices.Single(row => row.IsCurrent).Id.Should().Be(device.Id);
        }
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            // B 只拿到 A 的元数据，不会以为本机装了这个游戏；凭证与进行中的会话不会同步
            var app = await db.SteamAppTable.SingleAsync(row => row.AppId == 570);
            app.Name.Should().Be("Dota 2");
            app.Installed.Should().BeFalse();
            app.InstallDir.Should().BeNull();
            (await db.SteamLoginTokenTable.CountAsync()).Should().Be(0);
            (await db.UseAppRecordTable.CountAsync(row => row.EndTime == null)).Should().Be(0);
        }

        // 应用远端变更不会回写 outbox（不会来回反弹）
        (await a.Sync.GetStatusAsync()).PendingChanges.Should().Be(0);
        (await b.Sync.GetStatusAsync()).PendingChanges.Should().Be(0);

        // B 编辑 A 的会话备注；A 删除 B 的会话
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            var session = await db.UseAppRecordTable.SingleAsync(row => row.Note == "a1");
            session.Note = "edited on b";
            await db.SaveChangesAsync();
        }
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            db.UseAppRecordTable.Remove(await db.UseAppRecordTable.SingleAsync(row => row.Note == "b1"));
            await db.SaveChangesAsync();
        }
        (await b.Sync.GetStatusAsync()).PendingChanges.Should().Be(1);
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.RunAsync("test")).Should().BeNull();

        foreach (var device in new[] { a, b })
        {
            await using var db = await device.Factory.CreateDbContextAsync();
            (await db.UseAppRecordTable.Where(row => row.EndTime != null).Select(row => row.Note).ToListAsync()).Should().Equal("edited on b");
        }

        // 冲突：两边先后修改同一游戏的状态，较晚的修改胜出
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            (await db.LibraryGameMetaTable.SingleAsync()).Status = "dropped";
            await db.SaveChangesAsync();
        }
        await Task.Delay(20);
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            (await db.LibraryGameMetaTable.SingleAsync()).Status = "completed";
            await db.SaveChangesAsync();
        }
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        foreach (var device in new[] { a, b })
        {
            await using var db = await device.Factory.CreateDbContextAsync();
            (await db.LibraryGameMetaTable.SingleAsync()).Status.Should().Be("completed");
        }

        var status = await a.Sync.GetStatusAsync();
        status.Enabled.Should().BeTrue();
        status.Devices.Should().HaveCount(2);
        status.Devices.Single(device => !device.IsCurrent).Name.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task FullExport_KeepsPendingDeletesForOtherDevices()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        var b = Track(await TestDevice.CreateAsync(Path.Combine(_root, "b"), "device-b"));
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            db.UseAppRecordTable.Add(new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 1000, EndTime = 1600, Duration = 600, DeviceId = a.Id });
            await db.SaveChangesAsync();
        }
        (await a.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await b.Sync.RunAsync("test")).Should().BeNull();
        await using var remote = await b.Factory.CreateDbContextAsync();
        (await remote.UseAppRecordTable.CountAsync()).Should().Be(1);

        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            await db.UseAppRecordTable.ExecuteDeleteAsync();
            // 模拟旧版本升级，下一次同步先写全量快照。
            await db.Database.ExecuteSqlRawAsync("DELETE FROM sync_expanded_archive");
        }
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await remote.UseAppRecordTable.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Compaction_ReplacesOldSegmentsWithASnapshotThatNewDevicesCanReadAlone()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        (await a.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        for (var i = 0; i < SyncService.CompactThreshold + 1; i++)
        {
            await using (var db = await a.Factory.CreateDbContextAsync())
            {
                db.UseAppRecordTable.Add(new UseAppRecord { AppId = 10 + i, SteamId = "765", StartTime = 100 * i, EndTime = 100 * i + 50, Duration = 50, DeviceId = "device-a" });
                await db.SaveChangesAsync();
            }
            (await a.Sync.RunAsync("test")).Should().BeNull();
        }

        var segments = Directory.GetFiles(Path.Combine(_shared, "steam-stat-sync", "devices", "device-a"), "seg-*.ssec");
        segments.Length.Should().BeLessThan(SyncService.CompactThreshold);

        var c = Track(await TestDevice.CreateAsync(Path.Combine(_root, "c"), "device-c"));
        (await c.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await c.Sync.RunAsync("test")).Should().BeNull();
        await using var check = await c.Factory.CreateDbContextAsync();
        (await check.UseAppRecordTable.CountAsync()).Should().Be(SyncService.CompactThreshold + 1);
    }

    [Test]
    public async Task Snapshot_SurvivesOtherWritersWhileSegmentsUpload()
    {
        // 回归：快照读取曾与写版本共用一个连接，读事务横跨上传；期间其它服务写库后，升级写锁会得到 SQLITE_BUSY_SNAPSHOT（database is locked）
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            db.UseAppRecordTable.AddRange(Enumerable.Range(0, SyncEngine.ChunkSize + 10).Select(i =>
                new UseAppRecord { AppId = 10, SteamId = "765", StartTime = i * 10, EndTime = i * 10 + 5, Duration = 5, DeviceId = "device-a" }));
            await db.SaveChangesAsync();
        }
        (await a.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();

        var databaseFile = new AppPaths(Path.Combine(_root, "a")).DatabaseFile;
        var writes = 0;
        a.Sync.StorageOverride = (config, _) => new InterleavingStorage(new LocalFolderSyncStorage(config.FolderPath!, config.RemoteRoot), async () =>
        {
            // 模拟上传期间其它服务（游玩时长快照等）用自己的连接写库
            await using var other = new SqliteConnection(SqliteConnectionStrings.Create(databaseFile));
            await other.OpenAsync();
            await using var command = other.CreateCommand();
            command.CommandText = "CREATE TABLE IF NOT EXISTS other_writer (n INTEGER); INSERT INTO other_writer VALUES ($n)";
            command.Parameters.AddWithValue("$n", Interlocked.Increment(ref writes));
            await command.ExecuteNonQueryAsync();
        });

        (await a.Sync.RunAsync("test")).Should().BeNull();
        writes.Should().BeGreaterThan(1);
    }

    [Test]
    public async Task Disconnect_StopsCapturingAndForgetsCredentials()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        (await a.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await a.Sync.RunAsync("test")).Should().BeNull();

        (await a.Sync.DisableAsync(new SyncDisableRequest { ForgetCredentials = true })).Should().BeTrue();
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            db.UseAppRecordTable.Add(new UseAppRecord { AppId = 1, SteamId = "765", StartTime = 1, EndTime = 2, Duration = 1, DeviceId = "device-a" });
            await db.SaveChangesAsync();
            (await db.SyncOutboxTable.CountAsync()).Should().Be(0);
        }
        var status = await a.Sync.GetStatusAsync();
        status.Configured.Should().BeFalse();
        status.Config.Should().BeNull();
        (await a.Sync.RunAsync("test")).Should().Be("notConfigured");

        // 远端数据保留：重新连接（加入已有保险库）需要口令
        (await a.Sync.SetupAsync(Setup(_shared, null))).Error.Should().Be("passphraseRequired");
    }

    [Test]
    public async Task FriendArchive_SyncsAndMergesHandoverDuplicates()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        var b = Track(await TestDevice.CreateAsync(Path.Combine(_root, "b"), "device-b"));
        (await a.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await b.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();

        static FriendStatusRecord Online(long at, string value = "{\"state\":1}") => new()
        {
            AccountName = "alice", FriendSteamId = "7656", FriendPersonaName = "Bob", ChangeType = "state", PreviousValue = "{\"state\":0}", CurrentValue = value, Timestamp = at
        };

        // 服务端（A）和桌面（B）交接采集时各记了一条「上线」，相差 30 秒；B 另外记了一条之后的变化
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            db.FriendStatusRecordTable.Add(Online(1000));
            db.FriendTrackingTable.Add(new FriendTracking { AccountName = "alice", FriendSteamId = "7656", CreatedAt = 10 });
            await db.SaveChangesAsync();
        }
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            db.FriendStatusRecordTable.AddRange(Online(1030), Online(5000, "{\"state\":3}"));
            await db.SaveChangesAsync();
        }

        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await a.Sync.RunAsync("test")).Should().BeNull();

        foreach (var device in new[] { a, b })
        {
            await using var db = await device.Factory.CreateDbContextAsync();
            (await db.FriendStatusRecordTable.OrderBy(row => row.Timestamp).Select(row => row.CurrentValue).ToListAsync())
                .Should().Equal("{\"state\":1}", "{\"state\":3}");
            (await db.FriendTrackingTable.SingleAsync()).FriendSteamId.Should().Be("7656");
        }
    }

    [Test]
    public async Task Setup_RequiresAReasonablePassphraseForNewVaults()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        (await a.Sync.SetupAsync(Setup(_shared, "short"))).Error.Should().Be("weakPassphrase");
        (await a.Sync.SetupAsync(Setup(Path.Combine(_root, "missing"), Passphrase))).Error.Should().Be("configuration");
        (await a.Sync.TestAsync(Setup(_shared, null).Connection)).Should().Match<SyncTestResultDto>(result => result.Success && !result.VaultExists);
    }

    [Test]
    public void Triggers_AreIdempotentAndCoverEverySyncedTable()
    {
        var statements = SyncSchema.TriggerStatements().ToList();
        statements.Should().OnlyContain(statement => statement.Sql.Contains("IF NOT EXISTS"));
        SyncSchema.Tables.Select(spec => spec.Table).Should().NotContain(["steam_login_token", "nintendo_credential", "together_record", "steam_user", "sync_preference"]);
        statements.Select(statement => statement.Table).Distinct().Should().BeEquivalentTo(SyncSchema.Tables.Select(spec => spec.Table));
    }

    [Test]
    public async Task EnsureTriggers_RebuildsOnlyAnUpdateTriggerThatMissesAColumn()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                CREATE TABLE sync_control (id INTEGER PRIMARY KEY, enabled INTEGER, applying INTEGER);
                CREATE TABLE sync_outbox (table_name TEXT, row_id INTEGER, sync_key TEXT, op TEXT, changed_at INTEGER);
                CREATE TABLE achievement_game_archive (account_name TEXT, app_id INTEGER, steam_id TEXT, app_name TEXT, total INTEGER, unlocked INTEGER,
                    progress_total INTEGER, progress_unlocked INTEGER, all_total INTEGER, all_unlocked INTEGER, synced_at INTEGER);
                CREATE TRIGGER {SyncSchema.TriggerPrefix}achievement_game_archive_au AFTER UPDATE ON achievement_game_archive
                WHEN NEW.total IS NOT OLD.total
                BEGIN
                  SELECT 1;
                END;
                """;
            await command.ExecuteNonQueryAsync();
        }

        await SyncSchema.EnsureTriggersAsync(connection);

        async Task<string> TriggerSqlAsync()
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT sql FROM sqlite_master WHERE name = '{SyncSchema.TriggerPrefix}achievement_game_archive_au'";
            return (string)(await command.ExecuteScalarAsync())!;
        }
        (await TriggerSqlAsync()).Should().Contain("NEW.all_total IS NOT OLD.all_total");

        // 已是最新时不写库：这里每次打开连接都会运行
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT total_changes()";
            var before = await command.ExecuteScalarAsync();
            var schemaVersion = connection.CreateCommand();
            schemaVersion.CommandText = "PRAGMA schema_version";
            var version = await schemaVersion.ExecuteScalarAsync();
            await SyncSchema.EnsureTriggersAsync(connection);
            (await schemaVersion.ExecuteScalarAsync()).Should().Be(version);
            (await command.ExecuteScalarAsync()).Should().Be(before);
        }
    }

    [Test]
    public async Task TwoDevices_ShareArchivesReadStateAndLiveSessionsAndClaimOneNotification()
    {
        var a = Track(await TestDevice.CreateAsync(Path.Combine(_root, "a"), "device-a"));
        var b = Track(await TestDevice.CreateAsync(Path.Combine(_root, "b"), "device-b"));
        var view = new SyncSavedViewDto { Id = "vLibrary", Payload = """{"name":"Co-op","filter":{"match":"all","conditions":[]},"updatedAt":1}""" };
        await a.Sync.ImportSavedViewsAsync(new SyncSavedViewImportRequest { Views = [view] });
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            var session = new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 1000, EndTime = 4600, Duration = 3600, DeviceId = a.Id, AutoTags = 8 };
            db.UseAppRecordTable.Add(session);
            var now = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            db.UseAppRecordTable.Add(new UseAppRecord
            {
                AppId = 730, SteamId = "765", StartTime = now - 90, LastHeartbeat = now, DeviceId = a.Id
            });
            db.YearInReviewTable.Add(new YearInReviewRecord { SteamId = "765", Year = 2025, Result = "OK", Payload = [1, 2, 3] });
            db.CommunityCommentTable.Add(new CommunityCommentRecord
            {
                SteamId = "765", CommentId = "comment", AuthorName = "Author", PostedAt = 2000, Text = "Comment"
            });
            db.WeeklyIssueTable.Add(new WeeklyIssue
            {
                IssueKey = "2026-11-02", Number = 1, FromDay = "2026-11-02", ToDay = "2026-11-08", GeneratedAt = 5000,
                Payload = """{"editorial":{"text":"Published"}}"""
            });
            await db.SaveChangesAsync();
            db.TogetherRecordTable.Add(new TogetherRecord
            {
                SessionId = session.Id, SteamId = "765", FriendSteamId = "766", AppId = 570,
                StartTime = 2000, EndTime = 2100, Seconds = 100, ConfirmedSeconds = 50
            });
            await db.SaveChangesAsync();
        }
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            // 占用 A 上使用的本地会话 ID，远端记录仍应关联到正确的一局。
            db.UseAppRecordTable.Add(new UseAppRecord { AppId = 730, SteamId = "765", StartTime = 9000, DeviceId = b.Id });
            await db.SaveChangesAsync();
        }

        (await a.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.SetupAsync(Setup(_shared, Passphrase))).Success.Should().BeTrue();
        (await b.Sync.RunAsync("test")).Should().BeNull();

        var ongoing = (await b.Sync.ReadRemoteSessionsAsync()).Should().ContainSingle().Which;
        ongoing.DeviceId.Should().Be(a.Id);
        ongoing.DeviceName.Should().Be(Environment.MachineName);
        ongoing.AppId.Should().Be(730);
        using (var db = await b.Factory.CreateDbContextAsync())
            (await db.UseAppRecordTable.CountAsync(row => row.EndTime == null)).Should().Be(1);
        var notice = new SyncNotificationClaimRequest { Key = "report:weekly:weekly:2026-11-02" };
        (await Task.WhenAll(a.Sync.ClaimNotificationAsync(notice), b.Sync.ClaimNotificationAsync(notice)))
            .Count(accepted => accepted).Should().Be(1);
        (await a.Sync.ClaimNotificationAsync(notice)).Should().BeFalse();
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var friend = new SteamFriendDto
            {
                SteamId = "766", PersonaName = "Friend", PersonaState = 1, PersonaStateFlags = 0, Relationship = 3,
                GameName = "Test", GameId = "570", AvatarHash = "", LastLogOff = 0, LastLogOn = 0, RichPresence = "", Nickname = ""
            };
            var remote = new SteamFriendsDataDto("alice", friend with { SteamId = "765" }, [friend], (int)now);
            var payload = System.Text.Json.JsonSerializer.Serialize(remote, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO sync_friend_snapshot (account_id, device_id, observed_at, payload)
                VALUES ({"765"}, {a.Id}, {now}, {payload})
                """);
            (await a.Sync.RunAsync("presence")).Should().BeNull();
            (await b.Sync.RunAsync("presence")).Should().BeNull();
            await using var recipient = await b.Factory.CreateDbContextAsync();
            await recipient.Database.OpenConnectionAsync();
            var connection = (SqliteConnection)recipient.Database.GetDbConnection();
            var empty = new SteamFriendsResultDto { Status = "failure", Accounts = [], Resources = [] };
            var fresh = await SyncLiveData.MergeFriendsAsync(connection, empty, [], now, default);
            fresh.Accounts.Single().Friends.Single().GameId.Should().Be("570");
            var expired = await SyncLiveData.MergeFriendsAsync(connection, empty, [], now + 181, default);
            expired.Accounts.Single().Friends.Single().PersonaState.Should().Be(0);
        }
        (await b.Sync.ListSavedViewsAsync()).Should().ContainSingle().Which.Should().Be(view);
        await using (var db = await b.Factory.CreateDbContextAsync())
        {
            var issue = await db.WeeklyIssueTable.SingleAsync();
            (await db.YearInReviewTable.SingleAsync()).Payload.Should().Equal((byte)1, (byte)2, (byte)3);
            (await db.CommunityCommentTable.SingleAsync()).Text.Should().Be("Comment");
            (await db.UseAppRecordTable.SingleAsync(record => record.AppId == 570)).AutoTags.Should().Be(8);
            issue.ReadAt.Should().BeNull();
            issue.Payload.Should().Contain("Published");
            await db.WeeklyIssueTable.ExecuteUpdateAsync(update => update.SetProperty(row => row.ReadAt, 7000L));
            await db.Database.OpenConnectionAsync();
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await SemanticSchema.InstallAsync(connection, new AppSettings());
            await using var query = connection.CreateCommand();
            query.CommandText = "SELECT t.session_id FROM v_together t WHERE t.friend_steam_id = '766' AND t.app_id = 570 AND t.seconds = 100";
            var remoteSessionId = await db.UseAppRecordTable.Where(row => row.AppId == 570).Select(row => row.Id).SingleAsync();
            (await query.ExecuteScalarAsync()).Should().Be((long)remoteSessionId);
        }

        await b.Sync.SetSavedViewAsync(view with { Payload = null });
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await a.Sync.ListSavedViewsAsync()).Should().BeEmpty();
        await using (var db = await a.Factory.CreateDbContextAsync())
        {
            await db.UseAppRecordTable.Where(record => record.AppId == 730).ExecuteUpdateAsync(setters => setters
                .SetProperty(record => record.EndTime, record => record.LastHeartbeat)
                .SetProperty(record => record.Duration, 90));
        }
        (await a.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.RunAsync("test")).Should().BeNull();
        (await b.Sync.ReadRemoteSessionsAsync()).Should().BeEmpty();
        await using (var db = await a.Factory.CreateDbContextAsync())
            (await db.WeeklyIssueTable.SingleAsync()).ReadAt.Should().Be(7000);
    }

    private TestDevice Track(TestDevice device)
    {
        _services.Add(device.Sync);
        return device;
    }

    private static SyncSetupRequest Setup(string folder, string? passphrase)
        => new()
        {
            Connection = new SyncConnectRequest { Config = new SyncConfigDto { Backend = "folder", FolderPath = folder, IntervalMinutes = 15 } },
            Passphrase = passphrase == null ? null : IpcSecret.Encode(passphrase)
        };

    private sealed class TestDevice
    {
        public required string Id { get; init; }
        public required IDbContextFactory<AppDbContext> Factory { get; init; }
        public required SyncService Sync { get; init; }

        public static async Task<TestDevice> CreateAsync(string root, string deviceId)
        {
            var paths = new AppPaths(root);
            Directory.CreateDirectory(paths.DatabaseDirectory);
            var factory = new TestDbContextFactory(paths.DatabaseFile);
            await using (var db = await factory.CreateDbContextAsync())
            {
                await db.Database.MigrateAsync();
                db.DeviceTable.Add(new Device { Id = deviceId, Name = deviceId.ToUpperInvariant(), IsCurrent = true, CreatedAt = 1 });
                await db.SaveChangesAsync();
            }
            var deviceService = new DeviceService(factory, TimeProvider.System, NullLogger<DeviceService>.Instance);
            var environment = new AppEnvironment(false, "en-US", false, paths, "4.2.0");
            var sync = new SyncService(
                paths,
                new SyncConfigStore(paths, new FakeSecretStore(), NullLogger<SyncConfigStore>.Instance),
                new FakeHttpClientFactory(),
                deviceService,
                environment,
                new NoShellLauncher(),
                new NullEventBus(),
                TimeProvider.System,
                NullLogger<SyncService>.Instance) { RunAfterSetup = false };
            return new TestDevice { Id = deviceId, Factory = factory, Sync = sync };
        }
    }

    /// <summary>每次上传段之前先执行一次外部写入。</summary>
    private sealed class InterleavingStorage(ISyncStorage inner, Func<Task> beforeSegmentPut) : ISyncStorage
    {
        public Task<IReadOnlyList<SyncObjectInfo>> ListAsync(string prefix, CancellationToken cancellationToken = default) => inner.ListAsync(prefix, cancellationToken);
        public Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default) => inner.GetAsync(key, cancellationToken);
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => inner.DeleteAsync(key, cancellationToken);

        public async Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
        {
            if (SyncSegment.ParseObjectKey(key) != null) await beforeSegmentPut().ConfigureAwait(false);
            await inner.PutAsync(key, content, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        public string? Protect(string? plainText) => plainText == null ? null : "test:" + plainText;
        public string? Unprotect(string? protectedText) => protectedText?.StartsWith("test:") == true ? protectedText[5..] : null;
        public bool IsProtected(string? value) => value?.StartsWith("test:") == true;
    }

    private sealed class FakeHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class NoWindow : IMainWindowAccessor
    {
        public Task<MainWindowSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new MainWindowSnapshot(null, MainWindowAvailability.Missing));
    }

    private sealed class NullEventBus : IEventBus
    {
        public Task PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken = default) where TEvent : notnull => Task.CompletedTask;
    }

    private sealed class TestDbContextFactory(string databaseFile) : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(SqliteConnectionStrings.Create(databaseFile))
            .Options;

        public AppDbContext CreateDbContext() => new(_options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) => Task.FromResult(CreateDbContext());
    }
}
