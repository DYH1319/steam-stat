using System.Security.Cryptography;

namespace SteamStat.Server.Hosting;

/// <summary>
/// 服务端配置，全部来自环境变量（容器里最方便）。数据目录里有数据库、同步存储、配对记录和密钥文件，要一起备份。
/// </summary>
internal sealed record ServerOptions
{
    public required string DataDirectory { get; init; }
    public string Urls { get; init; } = "http://127.0.0.1:8787";
    public string Locale { get; init; } = "en-US";
    public string? SecretKey { get; init; }
    public string? AdminToken { get; init; }
    /// <summary>在反向代理（Caddy / Nginx）后面时读取 X-Forwarded-For，限流按真实地址算。</summary>
    public bool TrustProxy { get; init; }
    public bool IsDevelopment { get; init; }

    public string SecretKeyFile => Path.Combine(DataDirectory, "secret.key");
    public string AdminTokenFile => Path.Combine(DataDirectory, "admin-token");
    public string AuthFile => Path.Combine(DataDirectory, "server-auth.json");
    public string SyncStoreDirectory => Path.Combine(DataDirectory, "SyncStore");

    public static ServerOptions FromEnvironment(Func<string, string?> environment, string baseDirectory)
    {
        var inContainer = environment("DOTNET_RUNNING_IN_CONTAINER") is "true" or "1";
        var data = environment("STEAM_STAT_SERVER_DATA") is { Length: > 0 } configured
            ? configured
            : inContainer ? "/data" : Path.Combine(baseDirectory, "data");
        return new ServerOptions
        {
            DataDirectory = Path.GetFullPath(data),
            // 容器里由端口映射和反向代理把关；直接跑在机器上时默认只听本机，要给局域网用显式配置
            Urls = environment("STEAM_STAT_SERVER_URLS") is { Length: > 0 } urls ? urls : inContainer ? "http://0.0.0.0:8787" : "http://127.0.0.1:8787",
            Locale = environment("STEAM_STAT_SERVER_LOCALE") is { Length: > 0 } locale ? locale : "en-US",
            SecretKey = environment("STEAM_STAT_SERVER_SECRET_KEY") is { Length: > 0 } key ? key : null,
            AdminToken = environment("STEAM_STAT_SERVER_ADMIN_TOKEN") is { Length: > 0 } admin ? admin : null,
            TrustProxy = environment("STEAM_STAT_SERVER_TRUST_PROXY") is "true" or "1",
            IsDevelopment = environment("DOTNET_ENVIRONMENT") == "Development" || environment("ASPNETCORE_ENVIRONMENT") == "Development"
        };
    }

    /// <summary>凭证加密密钥：环境变量（Base64 的 32 字节）优先，否则读取或生成 secret.key。</summary>
    public byte[] LoadOrCreateSecretKey()
    {
        if (SecretKey != null)
        {
            var bytes = Convert.FromBase64String(SecretKey);
            if (bytes.Length != 32) throw new InvalidOperationException("STEAM_STAT_SERVER_SECRET_KEY must be 32 bytes encoded as Base64.");
            return bytes;
        }
        if (File.Exists(SecretKeyFile))
        {
            var bytes = Convert.FromBase64String(File.ReadAllText(SecretKeyFile).Trim());
            if (bytes.Length != 32) throw new InvalidOperationException($"{SecretKeyFile} is damaged.");
            return bytes;
        }
        var key = RandomNumberGenerator.GetBytes(32);
        PrivateFile.WriteAllText(SecretKeyFile, Convert.ToBase64String(key));
        return key;
    }
}

/// <summary>只有服务端进程的用户能读写的文件（0600）。先写临时文件再改名。</summary>
internal static class PrivateFile
{
    public static void WriteAllText(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var stream = new FileStream(temporary, options))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(content);
        }
        File.Move(temporary, path, overwrite: true);
    }
}
