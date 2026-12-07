using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using SteamStat.Core.Environment;
using SteamStat.Core.Settings;
using SteamStat.Server.Api;
using SteamStat.Server.Hosting;

var options = ServerOptions.FromEnvironment(Environment.GetEnvironmentVariable, AppContext.BaseDirectory);
// 数据目录里有数据库、Steam 凭证（加密）和密钥文件：只让服务端进程的用户访问
if (OperatingSystem.IsWindows()) Directory.CreateDirectory(options.DataDirectory);
else Directory.CreateDirectory(options.DataDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
var environment = new AppEnvironment(options.IsDevelopment, options.Locale, isSilentStart: true, new AppPaths(options.DataDirectory), ServerStatusService.Version);
Directory.CreateDirectory(environment.Paths.LogsDirectory);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
    EnvironmentName = options.IsDevelopment ? Environments.Development : Environments.Production
});
builder.WebHost.UseUrls(options.Urls);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Host.UseDefaultServiceProvider(provider =>
{
    provider.ValidateOnBuild = true;
    provider.ValidateScopes = true;
});

var logBuffer = new ServerLogBuffer(TimeProvider.System);
builder.Logging.ClearProviders()
    .AddSimpleConsole(console =>
    {
        console.SingleLine = true;
        console.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
    })
    .AddProvider(logBuffer)
    .SetMinimumLevel(options.IsDevelopment ? LogLevel.Debug : LogLevel.Information)
    .AddFilter("Microsoft", LogLevel.Warning)
    .AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information)
    .AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

// 国内网络优化的超时要在注册 HttpClient 弹性管道前确定（和桌面端一样，改后重启生效）
bool cnOptimized;
using (var loggerFactory = LoggerFactory.Create(logging => logging.AddSimpleConsole()))
using (var store = new JsonSettingsStore(environment.Paths, new AppSettingsFactory(environment), loggerFactory.CreateLogger<JsonSettingsStore>()))
{
    cnOptimized = store.GetSettings().Network?.CnOptimized == true;
}

builder.Services
    .AddSteamStatCore(access => SteamStat.Core.Http.SteamNetworkTuning.Apply(access, cnOptimized))
    .AddHeadlessPlatform(options)
    .AddSteamStatArchive(environment)
    .AddSteamStatServer(options, logBuffer);
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.AddPolicy(ServerApi.PairPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
if (options.TrustProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(forwarded =>
    {
        forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        forwarded.KnownIPNetworks.Clear();
        forwarded.KnownProxies.Clear();
    });
}

var app = builder.Build();
if (options.TrustProxy) app.UseForwardedHeaders();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Frame-Options"] = "DENY";
    headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data: https://avatars.steamstatic.com https://avatars.akamai.steamstatic.com; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    headers["Cache-Control"] = "no-store";
    await next();
});
app.UseRateLimiter();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(25) });
app.MapServerApi();
app.Logger.LogInformation("Steam Stat server {Version}: data in {DataDirectory}, listening on {Urls}", ServerStatusService.Version, options.DataDirectory, options.Urls);
await app.RunAsync();

namespace SteamStat.Server
{
    /// <summary>测试（WebApplicationFactory）用的入口类型。</summary>
    public partial class Program;
}
