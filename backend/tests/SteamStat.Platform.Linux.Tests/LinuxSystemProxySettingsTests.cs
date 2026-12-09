using FluentAssertions;
using SteamStat.Platform.Linux;

namespace SteamStat.Platform.Linux.Tests;

[TestFixture]
public sealed class LinuxSystemProxySettingsTests
{
    [Test]
    public void ManualHttpProxyAppliesToHttpsAndPreservesBypassRules()
    {
        var settings = LinuxSystemProxySettings.FromGSettings("""
            org.gnome.system.proxy mode 'manual'
            org.gnome.system.proxy use-same-proxy true
            org.gnome.system.proxy ignore-hosts ['localhost', '192.168.1.0/24', '*.internal', '[::1]']
            org.gnome.system.proxy.http host '127.0.0.1'
            org.gnome.system.proxy.http port 7890
            org.gnome.system.proxy.http enabled false
            """);

        settings.Source.Should().Be("gsettings");
        settings.ChromiumRules().Should().Be("http://127.0.0.1:7890");
        settings.Resolve(new Uri("https://github.com/")).Should().Be(new Uri("http://127.0.0.1:7890"));
        settings.Resolve(new Uri("https://git.internal/")).Should().BeNull();
        settings.Resolve(new Uri("https://192.168.1.10/")).Should().BeNull();
    }

    [Test]
    public void SeparateEndpointsKeepTheirProtocolAndSupportIpv6()
    {
        var settings = LinuxSystemProxySettings.FromGSettings("""
            org.gnome.system.proxy mode 'manual'
            org.gnome.system.proxy use-same-proxy false
            org.gnome.system.proxy.http host '127.0.0.1'
            org.gnome.system.proxy.http port 7890
            org.gnome.system.proxy.https host '::1'
            org.gnome.system.proxy.https port 7891
            org.gnome.system.proxy.socks host 'localhost'
            org.gnome.system.proxy.socks port 1080
            """);

        settings.ChromiumRules().Should().Be("http=http://127.0.0.1:7890;https=http://[::1]:7891;socks=socks5://localhost:1080");
        settings.Resolve(new Uri("https://example.org/")).Should().Be(new Uri("http://[::1]:7891"));
        settings.Resolve(new Uri("wss://example.org/")).Should().Be(new Uri("socks5://localhost:1080"));
    }

    [TestCase(null, "gsettingsUnavailable")]
    [TestCase("org.gnome.system.proxy mode 'none'", "gsettingsNone")]
    [TestCase("org.gnome.system.proxy mode 'auto'", "gsettingsAuto")]
    [TestCase("org.gnome.system.proxy mode 'manual'", "gsettingsInvalid")]
    public void MissingOrNonManualConfigurationIsDistinguished(string? output, string source)
        => LinuxSystemProxySettings.FromGSettings(output).Source.Should().Be(source);

    [Test]
    public void EnvironmentPreservesSchemeOverridesAndUsesAllProxyAsFallback()
    {
        var environment = new Dictionary<string, string>
        {
            ["ALL_PROXY"] = "socks5://localhost:1080",
            ["HTTP_PROXY"] = "http://localhost:8888",
            ["http_proxy"] = "localhost:7890",
            ["no_proxy"] = "example.org:8000,.internal,::1"
        };

        var settings = LinuxSystemProxySettings.FromEnvironment(key => environment.GetValueOrDefault(key))!;
        settings.Resolve(new Uri("http://example.org:9000/")).Should().Be(new Uri("http://localhost:7890"));
        settings.Resolve(new Uri("http://example.org:8000/")).Should().BeNull();
        settings.Resolve(new Uri("https://example.org/")).Should().Be(new Uri("socks5://localhost:1080"));
        settings.Resolve(new Uri("https://git.internal/")).Should().BeNull();
    }
}
