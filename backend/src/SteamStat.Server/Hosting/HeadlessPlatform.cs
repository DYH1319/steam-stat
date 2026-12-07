using System.Security.Cryptography;
using System.Text;
using ElectronNet.Features.Nintendo;
using ElectronNet.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SteamStat.Core.Platform;
using SteamStat.Core.Settings;

namespace SteamStat.Server.Hosting;

/// <summary>
/// 服务端没有本机 Steam、没有界面：平台端口全部是空实现，只有凭证保护是真的（见 <see cref="FileKeySecretStore"/>）。
/// </summary>
internal static class HeadlessPlatform
{
    public static IServiceCollection AddHeadlessPlatform(this IServiceCollection services, ServerOptions options)
    {
        services.AddSingleton<ISecretStore>(_ => new FileKeySecretStore(options.LoadOrCreateSecretKey()));
        services.AddSingleton<ISteamInstallLocator, NoSteamInstallLocator>();
        services.AddSingleton<IProcessController, NoProcessController>();
        services.AddSingleton<IDesktopActivityProbe, NoDesktopActivityProbe>();
        services.AddSingleton<IAutoStartManager, NoDesktopIntegration>();
        services.AddSingleton<IWindowPreferences, NoDesktopIntegration>();
        services.AddSingleton<IUpdaterController, NoDesktopIntegration>();
        services.AddSingleton<IAppRunningStatusJobController, NoDesktopIntegration>();
        services.AddSingleton<ICrashReportController, NoDesktopIntegration>();
        services.AddSingleton<NoShellLauncher>();
        services.AddSingleton<IShellLauncher>(provider => provider.GetRequiredService<NoShellLauncher>());
        services.AddSingleton<IFolderPicker>(provider => provider.GetRequiredService<NoShellLauncher>());
        services.TryAddSingleton<INintendoLoginWindow, NoNintendoLoginWindow>();
        return services;
    }
}

/// <summary>
/// 服务端的凭证保护：AES-256-GCM，密钥来自环境变量 STEAM_STAT_SERVER_SECRET_KEY 或数据目录下的 secret.key（权限 0600）。
/// 密钥和数据库放在一起时只能防「数据库单独泄露」；要防整盘泄露，请用环境变量 / Docker secret 提供密钥，并加密磁盘。
/// </summary>
internal sealed class FileKeySecretStore(byte[] key) : ISecretStore
{
    internal const string Prefix = "server:v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public string? Protect(string? plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return plainText;
        if (IsProtected(plainText)) return plainText;
        var plain = Encoding.UTF8.GetBytes(plainText);
        var payload = new byte[NonceSize + TagSize + plain.Length];
        var nonce = payload.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, payload.AsSpan(NonceSize + TagSize), payload.AsSpan(NonceSize, TagSize));
        return Prefix + Convert.ToBase64String(payload);
    }

    public string? Unprotect(string? protectedText)
    {
        if (string.IsNullOrEmpty(protectedText) || !IsProtected(protectedText)) return protectedText;
        try
        {
            var payload = Convert.FromBase64String(protectedText[Prefix.Length..]);
            if (payload.Length < NonceSize + TagSize) return null;
            var plain = new byte[payload.Length - NonceSize - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(payload.AsSpan(0, NonceSize), payload.AsSpan(NonceSize + TagSize), payload.AsSpan(NonceSize, TagSize), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return null;
        }
    }

    public bool IsProtected(string? value) => value?.StartsWith(Prefix, StringComparison.Ordinal) == true;
}

internal sealed class NoSteamInstallLocator : ISteamInstallLocator
{
    public SteamRegistrySnapshot ReadSteamRegistry() => new();
    public SteamActiveProcessSnapshot ReadActiveProcess() => new(0, 0, string.Empty, string.Empty, string.Empty);
    public IReadOnlyDictionary<int, SteamAppRegistrySnapshot> ReadAppRegistry() => new Dictionary<int, SteamAppRegistrySnapshot>();
    public bool HasRegistryKey(SteamRegistryKey key) => false;
    public void SetAutoLoginUser(string accountName, bool rememberPassword) { }
}

internal sealed class NoProcessController : IProcessController
{
    public IReadOnlyList<IProcessHandle> GetProcessesByNames(IEnumerable<string> processNames) => [];
    public bool StopWindowsService(string serviceName) => false;
    public IProcessHandle? StartProcess(string filePath, bool useShellExecute = false, string? arguments = null,
        string? workingDirectory = null, IReadOnlyDictionary<string, string>? environment = null) => null;
}

internal sealed class NoDesktopActivityProbe : IDesktopActivityProbe
{
    public DesktopActivitySample Sample() => new(null, null);
}

internal sealed class NoDesktopIntegration : IAutoStartManager, IWindowPreferences, IUpdaterController, IAppRunningStatusJobController, ICrashReportController
{
    public Task ApplyAsync(bool autoStart, bool silentStart, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void SetZoomFactor(double zoomFactor) { }
    public void SetWindowMaterial(string material) { }
    public void SetAutoUpdateEnabled(bool enabled) { }
    public void SetUpdateChannel(string channel) { }
    public void SetEnabled(bool enabled) { }
    public void SetInterval(TimeSpan interval) { }
    public void SetAfkDetection(bool enabled, TimeSpan threshold) { }
}

internal sealed class NoNintendoLoginWindow : INintendoLoginWindow
{
    public Task<bool> OpenAsync(Uri url, Action<string> onCallback, Action onClosed, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public void Close() { }
}
