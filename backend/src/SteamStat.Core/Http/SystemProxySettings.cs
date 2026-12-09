using System.Net;
using System.Text.RegularExpressions;

namespace SteamStat.Core.Http;

public interface ISystemProxySettingsSource
{
    SystemProxySettings Read();
}

public sealed record SystemProxySettings(string Source, Uri? Http = null, Uri? Https = null, Uri? Fallback = null, string BypassRules = "")
{
    public static SystemProxySettings Platform { get; } = new("platform");

    public bool UsesPlatform => Source is "platform" or "environmentNative" or "gsettingsAuto" or "gsettingsUnavailable";
    public bool HasProxy => Http != null || Https != null || Fallback != null;

    public Uri? Resolve(Uri destination)
    {
        if (IsBypassed(destination, BypassRules)) return null;

        return destination.Scheme switch
        {
            "http" => Http ?? Fallback,
            "https" => Https ?? Fallback,
            "ws" or "wss" => Fallback ?? Https ?? Http,
            _ => Fallback
        };
    }

    public string ChromiumRules()
    {
        if (Http == Https && Http != null && (Fallback == null || Fallback == Http))
            return ProxyEndpoint(Http);
        if (Http == null && Https == null && Fallback != null)
            return ProxyEndpoint(Fallback);

        var rules = new List<string>();
        if (Http != null) rules.Add($"http={ProxyEndpoint(Http)}");
        if (Https != null) rules.Add($"https={ProxyEndpoint(Https)}");
        if (Fallback != null) rules.Add($"socks={ProxyEndpoint(Fallback)}");
        return string.Join(';', rules);
    }

    private static string ProxyEndpoint(Uri uri) => $"{uri.Scheme}://{uri.Host}:{uri.Port}";

    private static bool IsBypassed(Uri destination, string rules)
    {
        var host = destination.IdnHost.Trim('[', ']').TrimEnd('.');
        var isIpAddress = IPAddress.TryParse(host, out var address);
        foreach (var rawRule in rules.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (rawRule == "*") return true;
            if (rawRule == "<local>" && !isIpAddress && !host.Contains('.')) return true;
            if (rawRule.Contains('/') && IPNetwork.TryParse(rawRule, out var network))
            {
                if (isIpAddress && network.Contains(address!)) return true;
                continue;
            }
            var rule = rawRule;
            var colon = rule.LastIndexOf(':');
            if (colon > 0 && (rule.IndexOf(':') == colon || rule[colon - 1] == ']')
                && int.TryParse(rule.AsSpan(colon + 1), out var port))
            {
                if (port != destination.Port) continue;
                rule = rule[..colon];
            }
            rule = rule.Trim('[', ']').TrimEnd('.');
            if (isIpAddress && IPAddress.TryParse(rule, out var excludedAddress) && address!.Equals(excludedAddress))
                return true;
            if (rule.StartsWith('.')) rule = "*" + rule;
            if (rule.Contains('*'))
            {
                var pattern = "^" + Regex.Escape(rule).Replace(@"\*", ".*", StringComparison.Ordinal) + "$";
                if (Regex.IsMatch(host, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))
                    return true;
            }
            else if (host.Equals(rule, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
