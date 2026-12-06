using ElectronNet.Features.Server;
using ElectronNet.Features.Sync;
using FluentAssertions;
using SteamStat.Core.Server;

namespace ElectronNet.Tests.Features.Server;

[TestFixture]
public sealed class ServerLinkServiceTests
{
    private static readonly SyncConfigFile ServerSync = new() { Backend = "server", VaultId = "vault-1" };

    private static ServerStatusDto Status(long now, long? leaseExpiresAt, bool joined = true, string vaultId = "vault-1") => new()
    {
        Now = now,
        Sync = new ServerSyncStateDto { Joined = joined, VaultExists = true, VaultId = vaultId },
        Accounts = [new ServerSteamAccountDto { AccountName = "Alice", State = ServerAccountStates.Online, LeaseExpiresAt = leaseExpiresAt }]
    };

    [Test]
    public void ServerCollects_OnlyWithALiveLeaseInTheSameVault()
    {
        var status = Status(now: 5000, leaseExpiresAt: 5180);
        ServerLinkService.IsServerCollecting(status, receivedAt: 100, now: 100, ServerSync, "alice").Should().BeTrue();
        ServerLinkService.IsServerCollecting(status, 100, 100, ServerSync, "bob").Should().BeFalse();

        // 服务端没加入同步、加入的是别的保险库、本机同步不是服务端存储：它记的档案到不了本机，本机自己记
        ServerLinkService.IsServerCollecting(Status(5000, 5180, joined: false), 100, 100, ServerSync, "alice").Should().BeFalse();
        ServerLinkService.IsServerCollecting(Status(5000, 5180, vaultId: "other"), 100, 100, ServerSync, "alice").Should().BeFalse();
        ServerLinkService.IsServerCollecting(status, 100, 100, new SyncConfigFile { Backend = "webdav", VaultId = "vault-1" }, "alice").Should().BeFalse();
        ServerLinkService.IsServerCollecting(status, 100, 100, null, "alice").Should().BeFalse();
        ServerLinkService.IsServerCollecting(Status(5000, null), 100, 100, ServerSync, "alice").Should().BeFalse();
        ServerLinkService.IsServerCollecting(null, 100, 100, ServerSync, "alice").Should().BeFalse();
    }

    [Test]
    public void Lease_IsMeasuredOnTheLocalClock()
    {
        // 服务端时钟比本机快一小时也没关系：剩余 180 秒按收到状态的本机时间算
        var status = Status(now: 3600 + 1000, leaseExpiresAt: 3600 + 1180);
        ServerLinkService.IsServerCollecting(status, receivedAt: 1000, now: 1179, ServerSync, "alice").Should().BeTrue();
        ServerLinkService.IsServerCollecting(status, receivedAt: 1000, now: 1180, ServerSync, "alice").Should().BeFalse();
    }
}
