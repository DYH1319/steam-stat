using ElectronNet.Models;
using ElectronNet.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SteamStat.Core.Events;

namespace ElectronNet.Tests.Features.Server;

[TestFixture]
public sealed class PresenceSessionTests
{
    private string _root = null!;
    private IDbContextFactory<AppDbContext> _factory = null!;
    private ManualClock _clock = null!;

    [SetUp]
    public async Task SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "steam-stat-presence-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _factory = new Factory(Path.Combine(_root, "steam-stat.db"));
        await using var db = await _factory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
        db.DeviceTable.Add(new Device { Id = "server", Name = "SERVER", IsCurrent = true, CreatedAt = 1 });
        await db.SaveChangesAsync();
        _clock = new ManualClock(DateTimeOffset.FromUnixTimeSeconds(10_000));
    }

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task Presence_RecordsASessionFromWhatTheAccountIsPlaying()
    {
        await using var recorder = Recorder();
        await recorder.HandleAsync(Playing("570"), CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(30));
        await recorder.HandleAsync(Playing(""), CancellationToken.None);

        await using var db = await _factory.CreateDbContextAsync();
        var session = await db.UseAppRecordTable.SingleAsync();
        session.Should().Match<UseAppRecord>(item => item.AppId == 570 && item.Source == "presence" && item.StartTime == 10_000
                                                     && item.EndTime == 11_800 && item.Duration == 1800 && item.DeviceId == "server");
    }

    [Test]
    public async Task Presence_EndsAtTheLastHeartbeatWhenTheCmSessionDrops()
    {
        await using var recorder = Recorder();
        await recorder.HandleAsync(Playing("570"), CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(2));
        await recorder.HandleAsync(Playing("570"), CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(3));
        await recorder.HandleAsync(new SteamSessionEnded("alice"), CancellationToken.None);

        await using var db = await _factory.CreateDbContextAsync();
        (await db.UseAppRecordTable.SingleAsync()).EndTime.Should().Be(10_120);
    }

    [Test]
    public async Task Presence_IgnoresNonSteamShortcuts()
    {
        PresenceSessionRecorder.ParseAppId("12345678901234567890").Should().Be(0);
        PresenceSessionRecorder.ParseAppId("730").Should().Be(730);
        await using var recorder = Recorder();
        await recorder.HandleAsync(Playing("12345678901234567890"), CancellationToken.None);
        await using var db = await _factory.CreateDbContextAsync();
        (await db.UseAppRecordTable.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Reconciler_KeepsTheLocalSessionWhenTheyOverlap()
    {
        await using (var db = await _factory.CreateDbContextAsync())
        {
            db.UseAppRecordTable.AddRange(
                new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 1000, EndTime = 4600, Duration = 3600, Source = "auto", DeviceId = "pc" },
                new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 1030, EndTime = 4500, Duration = 3470, Source = "presence", DeviceId = "server" },
                // 别的游戏、别的时间、正在进行的本机会话
                new UseAppRecord { AppId = 730, SteamId = "765", StartTime = 1030, EndTime = 2000, Duration = 970, Source = "presence", DeviceId = "server" },
                new UseAppRecord { AppId = 570, SteamId = "765", StartTime = 8000, EndTime = 9000, Duration = 1000, Source = "presence", DeviceId = "server" },
                new UseAppRecord { AppId = 440, SteamId = "765", StartTime = 20_000, LastHeartbeat = 20_600, Source = "auto", DeviceId = "pc" },
                new UseAppRecord { AppId = 440, SteamId = "765", StartTime = 20_100, EndTime = 20_500, Duration = 400, Source = "presence", DeviceId = "server" });
            await db.SaveChangesAsync();
        }

        await using (var db = await _factory.CreateDbContextAsync())
        {
            (await PresenceSessionReconciler.ReconcileAsync(db, CancellationToken.None)).Should().Be(2);
            (await db.UseAppRecordTable.Where(item => item.Source == "presence").Select(item => item.AppId).OrderBy(id => id).ToListAsync())
                .Should().Equal(570, 730);
            (await db.UseAppRecordTable.CountAsync(item => item.Source == "auto")).Should().Be(2);
        }
    }

    private PresenceSessionRecorder Recorder()
        => new(_factory, new DeviceService(_factory, _clock, NullLogger<DeviceService>.Instance), _clock, NullLogger<PresenceSessionRecorder>.Instance);

    private static FriendsChanged Playing(string gameId)
    {
        var self = new SteamFriendSnapshot("765", "Alice", 1, 0, 3, gameId.Length > 0 ? "Game" : "", gameId, "", 0, 0, "", null);
        return new FriendsChanged("alice", new SteamFriendsSnapshot("alice", self, [], 0));
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class Factory(string databaseFile) : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={databaseFile};Pooling=False")
            .Options;

        public AppDbContext CreateDbContext() => new(_options);
    }
}
