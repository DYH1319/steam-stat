namespace ElectronNet.Features.Server;

/// <summary>
/// 一个账号的 CM 档案（好友状态、游戏内状态、大厅与服务器、观测窗口、账号级采集）由谁记录。
/// 连着自建服务端、且服务端为这个账号续着采集租约时，桌面端只看不记，避免同一件事记两遍；
/// 租约过期（服务端断线）后桌面端自动接手。本机的游戏会话、截图、存档等永远由本机记录。
/// 没有注册实现时（只用本机、或者服务端自己）一律由本机记录。
/// </summary>
public interface ICollectionOwnership
{
    bool IsLocalCollector(string accountName);
}

/// <summary>采集归属变化（服务端开始 / 停止为这个账号续租约）。</summary>
public sealed record CollectionOwnershipChanged(string AccountName, bool IsLocal);

internal static class CollectionOwnershipExtensions
{
    public static bool IsLocal(this ICollectionOwnership? ownership, string accountName)
        => ownership?.IsLocalCollector(accountName) ?? true;
}
