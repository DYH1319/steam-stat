using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using SteamStat.Core.Server;
using SteamStat.Server.Auth;
using SteamStat.Server.Hosting;
using SteamStat.Server.Sync;

namespace SteamStat.Server.Tests;

[TestFixture]
public sealed class ServerAuthStoreTests
{
    private const string Admin = "ssa_admin_token_for_tests_0001";
    private string _root = null!;
    private ManualClock _clock = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "steam-stat-server-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _clock = new ManualClock(DateTimeOffset.FromUnixTimeSeconds(1_000_000));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private ServerAuthStore Store(string? adminToken = null)
        => new(new ServerOptions { DataDirectory = _root, AdminToken = adminToken }, _clock, NullLogger<ServerAuthStore>.Instance);

    private static ServerPairRequest Pair(string code, string deviceId = "0123456789abcdef0123456789abcdef")
        => new() { Code = code, DeviceId = deviceId, DeviceName = "Desk\u0007top" };

    [Test]
    public void FirstStart_WritesAnAdminTokenOnlyTheOwnerCanRead()
    {
        var store = Store();
        var token = File.ReadAllText(Path.Combine(_root, "admin-token")).Trim();
        token.Should().StartWith(ServerProtocol.AdminTokenPrefix);
        store.Authenticate(token).Should().Be(new ServerPrincipal(ServerPrincipalKind.Admin, null));
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(Path.Combine(_root, "admin-token")).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.GetUnixFileMode(Path.Combine(_root, "server-auth.json")).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        File.ReadAllText(Path.Combine(_root, "server-auth.json")).Should().NotContain(token);

        // 重启后沿用同一个令牌和服务端 ID
        var again = Store();
        again.ServerId.Should().Be(store.ServerId);
        again.Authenticate(token).Should().NotBeNull();
    }

    [Test]
    public void PairingCodes_WorkOnceAndExpire()
    {
        var store = Store(Admin);
        var code = store.CreatePairingCode();
        code.Code.Should().MatchRegex("^[A-HJ-NP-Z2-9]{8}$");

        var paired = store.Pair(Pair(code.Code.ToLowerInvariant()));
        paired.Should().NotBeNull();
        paired!.Token.Should().StartWith(ServerProtocol.DeviceTokenPrefix);
        store.Authenticate(paired.Token).Should().Be(new ServerPrincipal(ServerPrincipalKind.Device, "0123456789abcdef0123456789abcdef"));
        store.Pair(Pair(code.Code)).Should().BeNull();

        var expiring = store.CreatePairingCode();
        _clock.Advance(ServerAuthStore.PairingCodeLifetime + TimeSpan.FromSeconds(1));
        store.Pair(Pair(expiring.Code)).Should().BeNull();

        store.Devices(_ => false).Single().Name.Should().Be("Desktop");
        File.ReadAllText(Path.Combine(_root, "server-auth.json")).Should().NotContain(paired.Token).And.NotContain(code.Code);
    }

    [Test]
    public void PairingAgain_ReplacesTheOldTokenAndUnpairRevokesIt()
    {
        var store = Store(Admin);
        var first = store.Pair(Pair(Admin))!;
        var second = store.Pair(Pair(Admin))!;
        store.Authenticate(first.Token).Should().BeNull();
        store.Authenticate(second.Token).Should().NotBeNull();

        store.Unpair("0123456789abcdef0123456789abcdef").Should().BeTrue();
        store.Authenticate(second.Token).Should().BeNull();
        store.Unpair("0123456789abcdef0123456789abcdef").Should().BeFalse();
    }

    [TestCase("")]
    [TestCase("short")]
    [TestCase("../../etc/passwd")]
    [TestCase("devices/x")]
    public void Pair_RejectsDeviceIdsThatCouldEscapeItsSyncFolder(string deviceId)
        => Store(Admin).Pair(Pair(Admin, deviceId)).Should().BeNull();

    [Test]
    public void Authenticate_RejectsUnknownAndOversizedTokens()
    {
        var store = Store(Admin);
        store.Authenticate(null).Should().BeNull();
        store.Authenticate("ssd_" + new string('0', 64)).Should().BeNull();
        store.Authenticate(Admin + new string('x', 300)).Should().BeNull();
        store.Authenticate(Admin[..^1]).Should().BeNull();
    }

    [Test]
    public void ConfiguredAdminToken_MustNotBeGuessable()
    {
        var weak = () => Store("ssa_short");
        weak.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public void FailedAuthentication_IsThrottledPerAddress()
    {
        var limiter = new SteamStat.Server.Api.AuthFailureLimiter(_clock);
        for (var i = 0; i < 20; i++) limiter.RecordFailure("203.0.113.7");
        limiter.IsBlocked("203.0.113.7").Should().BeTrue();
        limiter.IsBlocked("198.51.100.1").Should().BeFalse();
        _clock.Advance(TimeSpan.FromMinutes(1));
        limiter.IsBlocked("203.0.113.7").Should().BeFalse();
    }

    [Test]
    public void Devices_OnlyWriteTheirOwnSyncFolder()
    {
        ServerSyncHost.CanWrite("dev-a1234", "devices/dev-a1234/seg-000000000001.ssec").Should().BeTrue();
        ServerSyncHost.CanWrite("dev-a1234", "vault.json").Should().BeTrue();
        ServerSyncHost.CanWrite("dev-a1234", "devices/dev-b1234/info.ssec").Should().BeFalse();
        ServerSyncHost.CanWrite("dev-a", "devices/dev-ab/info.ssec").Should().BeFalse();
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
