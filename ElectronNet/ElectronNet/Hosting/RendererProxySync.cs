using ElectronNET.API;
using ElectronNET.API.Entities;
using Microsoft.Extensions.Logging;
using SteamStat.Core.Http;

namespace ElectronNet.Hosting;

/// <summary>Applies the Host network policy to every Chromium session before it can make external requests.</summary>
internal sealed class RendererProxySync(ISteamNetworkController networkController, ILogger<RendererProxySync> logger) : IDisposable
{
    internal const string NintendoPartition = "steam-stat-nintendo-login";
    // Remove Chromium’s implicit link-local exceptions and restore only the shared loopback rules.
    private const string AllLoopback = "<-loopback>;localhost;*.localhost;127.0.0.0/8;[::1]";
    private static readonly (string Id, string Partition, bool Cache, string ProbeUrl)[] Sessions =
    [
        ("renderer", "", true, "https://store.steampowered.com/"),
        ("nintendo", NintendoPartition, true, "https://accounts.nintendo.com/"),
        ("updater", "electron-updater", false, "https://github.com/")
    ];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (string Mode, string? Rules, string? Bypass)> _applied = new();
    private bool _attached;

    internal async Task AttachAsync()
    {
        if (!_attached)
        {
            _attached = true;
            networkController.Changed += OnNetworkChanged;
        }
        await ApplyCurrentAsync().ConfigureAwait(false);
    }

    internal static ProxyConfig ToProxyConfig(SteamNetworkProfile profile)
    {
        if (profile.ProxyMode == SteamProxyMode.None)
            return new ProxyConfig(null!, null!, null!) { Mode = "direct" };
        if (profile.ProxyMode == SteamProxyMode.Custom && profile.ProxyUri is { } uri)
            return new ProxyConfig(null!, $"{uri.Scheme}://{uri.Authority}", AllLoopback) { Mode = "fixed_servers" };
        var system = profile.SystemProxy;
        if (system.UsesPlatform)
            return new ProxyConfig(null!, null!, null!) { Mode = "system" };
        if (!system.HasProxy)
            return new ProxyConfig(null!, null!, null!) { Mode = "direct" };

        var bypass = string.IsNullOrEmpty(system.BypassRules) ? AllLoopback : $"{AllLoopback};{system.BypassRules}";
        return new ProxyConfig(null!, system.ChromiumRules(), bypass) { Mode = "fixed_servers" };
    }

    internal async Task ApplyCurrentAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var config = ToProxyConfig(networkController.Current);
            var policy = (config.Mode, config.ProxyRules, config.ProxyBypassRules);
            foreach (var (id, partition, cache, _) in Sessions)
            {
                if (_applied.TryGetValue(id, out var current) && current == policy) continue;
                // A timeout can occur after Chromium changed the setting, so retry instead of trusting the old entry.
                _applied.Remove(id);
                await Electron.App.SetSessionProxyAsync(partition, cache, config).ConfigureAwait(false);
                _applied[id] = policy;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    internal async Task<IReadOnlyList<(string Id, string Url, string? Route)>> ResolveAsync()
        => await Task.WhenAll(Sessions.Select(async session =>
        {
            var (id, partition, cache, url) = session;
            string? route = null;
            try { route = await Electron.App.ResolveSessionProxyAsync(partition, cache, url).ConfigureAwait(false); }
            catch (Exception exception) { logger.LogWarning(exception, "Failed to resolve proxy for Chromium session {Session}", id); }
            return (id, url, route);
        })).ConfigureAwait(false);

    private void OnNetworkChanged(SteamNetworkProfile profile) => _ = ApplyChangeAsync();

    private async Task ApplyChangeAsync()
    {
        try { await ApplyCurrentAsync().ConfigureAwait(false); }
        catch (Exception exception) { logger.LogWarning(exception, "Failed to apply Chromium proxy settings"); }
    }

    public void Dispose() => networkController.Changed -= OnNetworkChanged;
}
