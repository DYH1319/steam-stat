using System.Net;
using ElectronNet.Features.Sync;
using FluentAssertions;

namespace ElectronNet.Tests.Features.Sync;

[TestFixture]
public sealed class SyncNetworkProxyTests
{
    private static readonly Uri ProxyAddress = new("http://127.0.0.1:7890");
    private readonly SyncNetworkProxy _proxy = new(new WebProxy(ProxyAddress));

    [TestCase("https://server.example.ts.net/api/v1/health")]
    [TestCase("wss://server.example.ts.net/api/v1/events")]
    [TestCase("https://SERVER.Example.TS.NET./api/v1/health")]
    public void TailnetHosts_BypassProxy(string url)
    {
        var destination = new Uri(url);

        _proxy.IsBypassed(destination).Should().BeTrue();
        _proxy.GetProxy(destination).Should().BeNull();
    }

    [TestCase("https://sync.example.com/")]
    [TestCase("https://example-ts.net/")]
    [TestCase("https://server.example.ts.net.example.com/")]
    public void OtherHosts_UseConfiguredProxy(string url)
    {
        var destination = new Uri(url);

        _proxy.IsBypassed(destination).Should().BeFalse();
        _proxy.GetProxy(destination).Should().Be(ProxyAddress);
    }
}
