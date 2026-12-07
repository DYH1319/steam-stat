using SteamStat.Core.Environment;

namespace ElectronNet.Services;

/// <summary>恢复相关文件都在 {UserData}/Restore 下。</summary>
internal sealed class RestorePaths(IAppPaths appPaths)
{
    internal string Root => Path.Combine(appPaths.UserDataDirectory, "Restore");
    internal string PendingDirectory => Path.Combine(Root, "pending");
    internal string PendingFile => Path.Combine(Root, "pending.json");
    internal string RendererStateFile => Path.Combine(Root, "renderer-state.json");
    internal string LastRestoreFile => Path.Combine(Root, "last-restore.json");
    internal string LastBackupFile => Path.Combine(Root, "last-backup.json");
}
