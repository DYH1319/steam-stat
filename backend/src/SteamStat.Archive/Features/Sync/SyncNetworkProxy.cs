using System.Net;

namespace ElectronNet.Features.Sync;

/// <summary>让同步和自建服务端的 Tailnet 域名通过本机的 Tailscale 网络访问。</summary>
internal sealed class SyncNetworkProxy(IWebProxy proxy) : IWebProxy
{
    public ICredentials? Credentials
    {
        get => proxy.Credentials;
        set => proxy.Credentials = value;
    }

    public Uri? GetProxy(Uri destination) => IsTailnetHost(destination) ? null : proxy.GetProxy(destination);

    public bool IsBypassed(Uri host) => IsTailnetHost(host) || proxy.IsBypassed(host);

    private static bool IsTailnetHost(Uri uri)
        => uri.IdnHost.TrimEnd('.').EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase);
}
