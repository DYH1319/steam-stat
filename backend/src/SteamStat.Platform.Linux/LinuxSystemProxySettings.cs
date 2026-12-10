using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using SteamStat.Core.Http;

namespace SteamStat.Platform.Linux;

internal sealed partial class LinuxSystemProxySettings : ISystemProxySettingsSource
{
    private readonly SystemProxySettings? _environment = FromEnvironment(Environment.GetEnvironmentVariable);

    // KDE uses its own settings provider. A GNOME schema with default values is not authoritative there.
    private readonly bool _isKde = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "")
        .Split(':').Contains("KDE", StringComparer.OrdinalIgnoreCase);

    public SystemProxySettings Read()
        => _environment ?? (_isKde ? SystemProxySettings.Platform : FromGSettings(ReadGSettings()));

    internal static SystemProxySettings? FromEnvironment(Func<string, string?> get)
    {
        string? Value(string variable) => get(variable) ?? get(variable.ToUpperInvariant());

        var allValue = Value("all_proxy");
        var httpValue = Value("http_proxy");
        var httpsValue = Value("https_proxy");
        if (string.IsNullOrWhiteSpace(allValue) && string.IsNullOrWhiteSpace(httpValue) && string.IsNullOrWhiteSpace(httpsValue))
            return null;

        var http = ParseEnvironmentEndpoint(UseFallback(httpValue, allValue));
        var https = ParseEnvironmentEndpoint(UseFallback(httpsValue, allValue));
        // Platform resolution preserves authentication and schemes that Electron cannot share.
        if (UseFallback(httpValue, allValue) != null && http == null || UseFallback(httpsValue, allValue) != null && https == null)
            return new("environmentNative");

        return new("environment", http, https, BypassRules: BypassRules((Value("no_proxy") ?? "").Split(',')));
    }

    private static string? UseFallback(string? value, string? fallback)
        => !string.IsNullOrWhiteSpace(value) ? value : !string.IsNullOrWhiteSpace(fallback) ? fallback : null;

    private static Uri? ParseEnvironmentEndpoint(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!value.Contains("://", StringComparison.Ordinal)) value = "http://" + value;
        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https" or "socks4" or "socks5"
            && uri.UserInfo.Length == 0 && uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.Port > 0 ? uri : null;
    }

    internal static SystemProxySettings FromGSettings(string? output)
    {
        const string root = "org.gnome.system.proxy";
        if (output == null) return new("gsettingsUnavailable");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length == 3) values[fields[0] + "/" + fields[1]] = fields[2];
        }

        string? Get(string schema, string key) => values.GetValueOrDefault(schema + "/" + key);
        Uri? Endpoint(string protocol, string scheme)
        {
            var schema = root + "." + protocol;
            var host = Get(schema, "host")?.Trim('\'', '"');
            if (string.IsNullOrWhiteSpace(host)
                || !int.TryParse(Get(schema, "port"), NumberStyles.None, CultureInfo.InvariantCulture, out var port)
                || port is < 1 or > 65535)
                return null;
            host = host.Trim('[', ']');
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown) return null;
            return new UriBuilder(scheme, host, port).Uri;
        }

        switch (Get(root, "mode"))
        {
            case "'none'": return new("gsettingsNone");
            case "'auto'": return new("gsettingsAuto");
            case "'manual'":
                var http = Endpoint("http", "http");
                var https = Get(root, "use-same-proxy") == "true" && http != null
                    ? http
                    : Endpoint("https", "http") ?? http;
                var socks = Endpoint("socks", "socks5");
                var ignores = GVariantStrings().Matches(Get(root, "ignore-hosts") ?? "")
                    .Select(match => match.Groups[1].Value);
                return new(http == null && https == null && socks == null ? "gsettingsInvalid" : "gsettings",
                    http, https, socks, BypassRules(ignores));
            default:
                return new("gsettingsUnavailable");
        }
    }

    private static string BypassRules(IEnumerable<string> rules)
        => string.Join(';', rules.Select(rule => rule.Trim())
            .Where(rule => rule == "<local>" || HostRule().IsMatch(rule))
            .Select(rule => System.Net.IPAddress.TryParse(rule, out var ip) && rule.Contains(':') ? $"[{ip}]" : rule)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase));

    [GeneratedRegex("'([^'\\\\]*)'")]
    private static partial Regex GVariantStrings();

    [GeneratedRegex(@"\A(?:[a-zA-Z0-9_.:*%\[\]-]+|[0-9a-fA-F:.]+/[0-9]{1,3})\z")]
    private static partial Regex HostRule();

    private static string? ReadGSettings()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("gsettings")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                ArgumentList = { "list-recursively", "org.gnome.system.proxy" }
            }
        };
        try
        {
            if (!process.Start()) return null;
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
            return process.ExitCode == 0 && errors.GetAwaiter().GetResult().Length == 0
                ? output.GetAwaiter().GetResult()
                : null;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception) { }
            return null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or IOException)
        {
            return null;
        }
    }
}
