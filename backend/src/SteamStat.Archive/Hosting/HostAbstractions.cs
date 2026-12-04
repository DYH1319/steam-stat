using SteamStat.Contracts.Ipc;

namespace ElectronNet.Hosting;

/// <summary>交给系统处理的外部操作（默认浏览器打开链接、在文件管理器中显示文件）。URL 与路径由 Host 生成，不来自渲染层。</summary>
internal interface IShellLauncher
{
    Task<bool> OpenExternalAsync(string url);
    Task<bool> ShowItemInFolderAsync(string fullPath);
}

/// <summary>让用户选一个文件夹（桌面端是系统对话框；没有界面的宿主返回 null）。</summary>
internal interface IFolderPicker
{
    Task<string?> PickFolderAsync();
}

/// <summary>没有界面的宿主（自建服务端）用的空实现。</summary>
internal sealed class NoShellLauncher : IShellLauncher, IFolderPicker
{
    public Task<bool> OpenExternalAsync(string url) => Task.FromResult(false);
    public Task<bool> ShowItemInFolderAsync(string fullPath) => Task.FromResult(false);
    public Task<string?> PickFolderAsync() => Task.FromResult<string?>(null);
}

internal sealed record AppSettingsChanged(AppSettingsDto Settings);

internal sealed record UpdaterStateChanged(UpdaterEventDto Event);

internal sealed record AchievementArchiveSyncChanged(AchievementArchiveSyncStatusDto Status);

internal sealed record TrayCommandIssued(TrayCommandDto Command);
