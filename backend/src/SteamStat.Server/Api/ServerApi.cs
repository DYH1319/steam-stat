using System.Net.WebSockets;
using System.Reflection;
using ElectronNet.Services;
using Microsoft.AspNetCore.Http.Features;
using SteamStat.Core.Server;
using SteamStat.Core.Sync;
using SteamStat.Server.Auth;
using SteamStat.Server.Hosting;
using SteamStat.Server.Realtime;
using SteamStat.Server.Steam;
using SteamStat.Server.Sync;

namespace SteamStat.Server.Api;

/// <summary>
/// HTTP 接口。除了 health 和 pair，所有接口都要 Bearer 令牌（设备令牌或管理令牌）；
/// 同步对象只有设备能读写，而且只能写自己目录下的对象。错误一律是 {"error":"code"}，不带异常文本。
/// </summary>
internal static class ServerApi
{
    internal const string PairPolicy = "pair";
    private const string PrincipalKey = "steam-stat.principal";
    private const long MaxObjectBytes = 256L * 1024 * 1024;

    public static void MapServerApi(this WebApplication app)
    {
        var api = app.MapGroup(ServerProtocol.ApiPrefix);
        api.MapGet("/health", (ServerStatusService status) => Results.Json(status.Health(), ServerProtocol.Json));
        // 设备 ID 决定它能写哪个同步目录：不能冒用服务端自己的
        api.MapPost("/pair", (ServerPairRequest request, ServerAuthStore auth, DeviceService devices) =>
            !string.Equals(request.DeviceId.Trim(), devices.CurrentDeviceId, StringComparison.OrdinalIgnoreCase) && auth.Pair(request) is { } response
                ? Results.Json(response, ServerProtocol.Json)
                : Error(StatusCodes.Status400BadRequest, "invalidCode"))
            .RequireRateLimiting(PairPolicy);

        var secured = api.MapGroup(string.Empty).AddEndpointFilter(Authenticate);
        secured.MapGet("/status", async (ServerStatusService status, CancellationToken cancellationToken) =>
            Results.Json(await status.GetAsync(cancellationToken), ServerProtocol.Json));
        secured.MapPost("/pairing-codes", (ServerAuthStore auth) => Results.Json(auth.CreatePairingCode(), ServerProtocol.Json));
        secured.MapDelete("/devices/{deviceId}", (string deviceId, ServerAuthStore auth, ServerEventHub hub, ServerSteamAccounts accounts) =>
        {
            if (!auth.Unpair(deviceId)) return Error(StatusCodes.Status404NotFound, "notFound");
            hub.Disconnect(deviceId);
            accounts.MarkStatusDirty();
            return Results.NoContent();
        });

        secured.MapPost("/steam/login", (ServerLoginStartRequest request, ServerSteamAccounts accounts) =>
        {
            var result = accounts.StartLogin(request);
            return result.Started ? Results.Json(result, ServerProtocol.Json) : Error(StatusCodes.Status409Conflict, result.Error ?? "failed");
        });
        secured.MapGet("/steam/login", (ServerSteamAccounts accounts) => Results.Json(new
        {
            inProgress = accounts.LoginInProgress,
            last = accounts.LastLogin
        }, ServerProtocol.Json));
        secured.MapPost("/steam/login/input", (ServerLoginInputRequest request, ServerSteamAccounts accounts) =>
            accounts.SendLoginInput(request) ? Results.NoContent() : Error(StatusCodes.Status400BadRequest, "invalid"));
        secured.MapPut("/steam/accounts/{accountName}", async (string accountName, ServerAccountUpdateRequest request, ServerSteamAccounts accounts) =>
            await accounts.UpdateAccountAsync(accountName, request) ? Results.NoContent() : Error(StatusCodes.Status404NotFound, "notFound"));
        secured.MapDelete("/steam/accounts/{accountName}", async (string accountName, ServerSteamAccounts accounts) =>
            await accounts.RemoveAccountAsync(accountName) ? Results.NoContent() : Error(StatusCodes.Status404NotFound, "notFound"));

        secured.MapPost("/sync/join", async (ServerSyncJoinRequest request, ServerSyncHost sync, ServerSteamAccounts accounts, CancellationToken cancellationToken) =>
        {
            var result = await sync.JoinAsync(request.Passphrase, cancellationToken);
            accounts.MarkStatusDirty();
            return Results.Json(result, ServerProtocol.Json);
        });
        secured.MapPost("/sync/leave", async (ServerSyncHost sync, ServerSteamAccounts accounts, CancellationToken cancellationToken) =>
        {
            await sync.LeaveAsync(cancellationToken);
            accounts.MarkStatusDirty();
            return Results.NoContent();
        });

        secured.MapGet("/sync/objects", async (HttpContext context, string? prefix, ServerSyncHost sync, CancellationToken cancellationToken) =>
        {
            if (DeviceOf(context) == null) return Error(StatusCodes.Status403Forbidden, "deviceOnly");
            prefix ??= string.Empty;
            if (!IsValidPrefix(prefix)) return Error(StatusCodes.Status400BadRequest, "invalidKey");
            return Results.Json(await sync.Storage.ListAsync(prefix, cancellationToken), ServerProtocol.Json);
        });
        secured.MapGet("/sync/objects/{**key}", async (HttpContext context, string key, ServerSyncHost sync, CancellationToken cancellationToken) =>
        {
            if (DeviceOf(context) == null) return Error(StatusCodes.Status403Forbidden, "deviceOnly");
            if (!SyncKeys.IsValid(key)) return Error(StatusCodes.Status400BadRequest, "invalidKey");
            var content = await sync.Storage.GetAsync(key, cancellationToken);
            return content == null ? Error(StatusCodes.Status404NotFound, "notFound") : Results.Bytes(content, "application/octet-stream");
        });
        secured.MapPut("/sync/objects/{**key}", async (HttpContext context, string key, ServerSyncHost sync, CancellationToken cancellationToken) =>
        {
            if (DeviceOf(context) is not { } deviceId) return Error(StatusCodes.Status403Forbidden, "deviceOnly");
            if (!SyncKeys.IsValid(key)) return Error(StatusCodes.Status400BadRequest, "invalidKey");
            var notice = ServerSyncHost.IsNoticeKey(key);
            if (notice && !string.Equals(context.Request.Headers.IfNoneMatch, "*", StringComparison.Ordinal))
                return Error(StatusCodes.Status400BadRequest, "conditionalWriteRequired");
            if (!notice && !ServerSyncHost.CanWrite(deviceId, key)) return Error(StatusCodes.Status403Forbidden, "notYourObject");
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = notice ? 1024 : MaxObjectBytes;
            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, cancellationToken);
            var content = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
            if (notice)
            {
                if (content.Length > 1024) return Error(StatusCodes.Status413PayloadTooLarge, "tooLarge");
                return await sync.Storage.TryCreateAsync(key, content, cancellationToken)
                    ? Results.NoContent()
                    : Results.StatusCode(StatusCodes.Status412PreconditionFailed);
            }
            await sync.Storage.PutAsync(key, content, cancellationToken);
            sync.OnObjectWritten(deviceId, key);
            return Results.NoContent();
        });
        secured.MapDelete("/sync/objects/{**key}", async (HttpContext context, string key, ServerSyncHost sync, CancellationToken cancellationToken) =>
        {
            if (DeviceOf(context) is not { } deviceId) return Error(StatusCodes.Status403Forbidden, "deviceOnly");
            if (!SyncKeys.IsValid(key)) return Error(StatusCodes.Status400BadRequest, "invalidKey");
            if (!ServerSyncHost.CanWrite(deviceId, key) || key == SyncVaultFile.Key) return Error(StatusCodes.Status403Forbidden, "notYourObject");
            await sync.Storage.DeleteAsync(key, cancellationToken);
            return Results.NoContent();
        });

        secured.MapGet("/logs", (int? limit, ServerLogBuffer logs) => Results.Json(logs.Tail(Math.Clamp(limit ?? 500, 1, 2000)), ServerProtocol.Json));

        secured.MapGet("/ws", async (HttpContext context, ServerEventHub hub, ServerAuthStore auth, ServerStatusService status, ServerSteamAccounts accounts, IHostApplicationLifetime lifetime, TimeProvider timeProvider) =>
        {
            if (!context.WebSockets.IsWebSocketRequest) return Error(StatusCodes.Status400BadRequest, "webSocketOnly");
            var deviceId = DeviceOf(context);
            var now = timeProvider.GetUtcNow().ToUnixTimeSeconds();
            var initial = new List<ServerEvent>
            {
                ServerEvent.Create(ServerEventTypes.Hello, new ServerHelloEvent(auth.ServerId, deviceId, ServerProtocol.Version), now),
                ServerEvent.Create(ServerEventTypes.Status, await status.GetAsync(context.RequestAborted), now)
            };
            initial.AddRange(accounts.Snapshots.Select(snapshot =>
                ServerEvent.Create(ServerEventTypes.Friends, new ServerFriendsEvent(snapshot.AccountName, snapshot), now)));
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
            accounts.MarkStatusDirty();
            await hub.RunAsync(socket, deviceId, initial, linked.Token);
            accounts.MarkStatusDirty();
            return Results.Empty;
        });

        app.MapGet("/", () => Embedded("index.html", "text/html; charset=utf-8"));
        app.MapGet("/app.js", () => Embedded("app.js", "text/javascript; charset=utf-8"));
        app.MapGet("/app.css", () => Embedded("app.css", "text/css; charset=utf-8"));
    }

    private static async ValueTask<object?> Authenticate(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var failures = context.RequestServices.GetRequiredService<AuthFailureLimiter>();
        if (failures.IsBlocked(address)) return Error(StatusCodes.Status429TooManyRequests, "tooManyAttempts");
        var header = context.Request.Headers.Authorization.ToString();
        var bearer = header.StartsWith("Bearer ", StringComparison.Ordinal) ? header["Bearer ".Length..].Trim() : null;
        var principal = context.RequestServices.GetRequiredService<ServerAuthStore>().Authenticate(bearer);
        if (principal == null)
        {
            failures.RecordFailure(address);
            return Error(StatusCodes.Status401Unauthorized, "unauthorized");
        }
        context.Items[PrincipalKey] = principal;
        return await next(invocation);
    }

    private static string? DeviceOf(HttpContext context)
        => context.Items[PrincipalKey] is ServerPrincipal { Kind: ServerPrincipalKind.Device, DeviceId: { } deviceId } ? deviceId : null;

    private static bool IsValidPrefix(string prefix)
    {
        try
        {
            SyncKeys.ValidatePrefix(prefix);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static IResult Error(int status, string code) => Results.Json(new { error = code }, ServerProtocol.Json, statusCode: status);

    private static IResult Embedded(string name, string contentType)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"wwwroot/{name}");
        if (stream == null) return Results.NotFound();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Results.Bytes(buffer.ToArray(), contentType);
    }
}

/// <summary>令牌猜测限流：同一地址一分钟内认证失败 20 次后，这一分钟剩下的请求直接拒绝。</summary>
internal sealed class AuthFailureLimiter(TimeProvider timeProvider)
{
    private const int MaxFailures = 20;
    private const int MaxTrackedAddresses = 4096;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int Count, DateTimeOffset Since)> _failures = new();

    public bool IsBlocked(string address)
        => _failures.TryGetValue(address, out var entry) && entry.Count >= MaxFailures && timeProvider.GetUtcNow() - entry.Since < Window;

    public void RecordFailure(string address)
    {
        var now = timeProvider.GetUtcNow();
        if (_failures.Count >= MaxTrackedAddresses)
        {
            foreach (var stale in _failures.Where(item => now - item.Value.Since >= Window).Select(item => item.Key).ToList()) _failures.TryRemove(stale, out _);
        }
        _failures.AddOrUpdate(address, (1, now), (_, entry) => now - entry.Since >= Window ? (1, now) : (entry.Count + 1, entry.Since));
    }
}
