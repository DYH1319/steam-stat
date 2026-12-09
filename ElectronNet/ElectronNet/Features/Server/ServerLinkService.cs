using System.Net;
using ElectronNet.Features.Sync;
using ElectronNet.Hosting;
using ElectronNet.Infrastructure;
using ElectronNet.Services;
using Microsoft.Extensions.Logging;
using SteamStat.Contracts.Ipc;
using SteamStat.Core.Environment;
using SteamStat.Core.Events;
using SteamStat.Core.Http;
using SteamStat.Core.Sessions;
using SteamStat.Core.Sync;
using Wire = SteamStat.Core.Server;

namespace ElectronNet.Features.Server;

/// <summary>服务端连接状态变化（转发给渲染层）。</summary>
internal sealed record ServerLinkChanged(ServerLinkStatusDto Status);

/// <summary>服务端上的 Steam 登录进度（转发给渲染层）。</summary>
internal sealed record ServerLoginProgress(SteamLoginEventDto Event);

/// <summary>服务端推来的好友快照：本机没登录这个账号时，好友页靠它实时更新。</summary>
internal sealed record ServerFriendsReceived(FriendsChanged Friends);

/// <summary>经服务端的同步存储。单独一个类：<see cref="SyncService"/> 依赖它，而 <see cref="ServerLinkService"/> 依赖同步。</summary>
internal sealed class ServerSyncStorageFactory(ServerConnectionStore connectionStore) : IServerSyncStorageFactory
{
    public ISyncStorage? Create(HttpClient http)
        => connectionStore.Read() is { } connection
            ? new Wire.ServerSyncStorage(new Wire.SteamStatServerClient(http, connection.BaseUri, connection.Token))
            : null;
}

/// <summary>
/// 桌面端和自建服务端之间的连接：配对、实时通道（断线自动重连）、采集租约、经服务端的同步存储。
/// <list type="bullet">
/// <item>实时通道收到「新段」就让同步立即拉取；本机有变更时同步在 5 秒内推上去（见 <see cref="SyncService"/> 的实时模式）。</item>
/// <item>服务端为一个账号续着租约、而且它已加入本机所在的保险库时，这个账号的 CM 档案由服务端记，本机只看不记（<see cref="ICollectionOwnership"/>）。
/// 租约过期（服务端断线约三分钟）后本机自动接手。</item>
/// <item>本机没登录、服务端登录着的账号，好友快照来自服务端的实时推送。</item>
/// </list>
/// </summary>
internal sealed class ServerLinkService(
    ServerConnectionStore connectionStore,
    SyncConfigStore syncConfigStore,
    SyncService syncService,
    DeviceService deviceService,
    ISteamSessionAccessor sessions,
    IHttpClientFactory httpClientFactory,
    SyncNetworkProxy proxy,
    ISteamNetworkController networkController,
    IEventBus eventBus,
    AppEnvironment environment,
    TimeProvider timeProvider,
    ILogger<ServerLinkService> logger) : ICollectionOwnership, IAsyncDisposable
{
    private static readonly TimeSpan OwnershipCheck = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan IncompatibleRetry = TimeSpan.FromMinutes(10);

    private readonly IWebProxy _webSocketProxy = SteamNetworkProxy.ForWebSockets(proxy);
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<string, SteamFriendsSnapshot> _friends = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _remoteOwned = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private CancellationTokenSource? _reconnect;
    private Task _loop = Task.CompletedTask;
    private ITimer? _ownershipTimer;
    private string _state = "disabled";
    private string? _lastError;
    private long _lastSeenAt;
    private Wire.ServerStatusDto? _status;
    private long _statusReceivedAt;
    private int _disposed;

    #region 生命周期

    public void Start()
    {
        networkController.Changed += OnNetworkChanged;
        _loop = Task.Run(() => RunAsync(_lifetime.Token));
        _ownershipTimer ??= timeProvider.CreateTimer(_ => _ = RecomputeOwnershipAsync(), null, OwnershipCheck, OwnershipCheck);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var backoff = TimeSpan.FromSeconds(2);
        while (!cancellationToken.IsCancellationRequested)
        {
            var connection = connectionStore.Read();
            if (connection == null)
            {
                SetState("disabled", null);
                await WaitAsync(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
                continue;
            }
            SetState("connecting", null);
            var wait = backoff;
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Volatile.Write(ref _reconnect, attempt);
            try
            {
                using var http = httpClientFactory.CreateClient(SyncService.HttpClientName);
                var client = new Wire.SteamStatServerClient(http, connection.BaseUri, connection.Token);
                await client.GetHealthAsync(attempt.Token).ConfigureAwait(false);
                ApplyStatus(await client.GetStatusAsync(attempt.Token).ConfigureAwait(false));
                backoff = TimeSpan.FromSeconds(2);
                await client.ListenAsync(OnEventAsync, _webSocketProxy, attempt.Token).ConfigureAwait(false);
                SetState("offline", "disconnected");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception) when (attempt.IsCancellationRequested)
            {
                // 配对 / 取消配对：立即用新的连接重来
                continue;
            }
            catch (Wire.ServerApiException exception) when (exception.Kind == Wire.ServerApiErrorKind.Unauthorized)
            {
                logger.LogWarning("The server rejected this device; it has to be paired again");
                SetState("unauthorized", "unauthorized");
                wait = Timeout.InfiniteTimeSpan;
            }
            catch (Wire.ServerApiException exception) when (exception.Kind == Wire.ServerApiErrorKind.Incompatible)
            {
                logger.LogWarning("The server is not compatible with this version");
                SetState("incompatible", "incompatible");
                wait = IncompatibleRetry;
            }
            catch (Exception exception) when (exception is Wire.ServerApiException or HttpRequestException or IOException)
            {
                logger.LogInformation("Server connection lost ({ExceptionType}); retrying in {Delay}", exception.GetType().Name, backoff);
                SetState("offline", exception is Wire.ServerApiException api ? ErrorOf(api) : "unreachable");
                backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Server connection crashed");
                SetState("offline", "failed");
                backoff = MaxBackoff;
            }
            await RecomputeOwnershipAsync().ConfigureAwait(false);
            await WaitAsync(wait, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>等到超时或被叫醒（配对 / 取消配对）。</summary>
    private async Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await _wake.WaitAsync(delay, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void Wake()
    {
        try
        {
            if (_wake.CurrentCount == 0) _wake.Release();
        }
        catch (Exception exception) when (exception is SemaphoreFullException or ObjectDisposedException)
        {
        }
    }

    private void OnNetworkChanged(SteamNetworkProfile profile)
    {
        if (Volatile.Read(ref _disposed) == 0) Reconnect();
    }

    /// <summary>换了连接：断开当前的实时通道，从头再来。</summary>
    private void Restart()
    {
        lock (_lock)
        {
            _status = null;
            _friends.Clear();
        }
        Reconnect();
    }

    private void Reconnect()
    {
        try
        {
            Volatile.Read(ref _reconnect)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        Wake();
    }

    #endregion

    #region 实时事件

    private async Task OnEventAsync(Wire.ServerEvent serverEvent)
    {
        Interlocked.Exchange(ref _lastSeenAt, timeProvider.GetUtcNow().ToUnixTimeSeconds());
        switch (serverEvent.Type)
        {
            case Wire.ServerEventTypes.Hello:
                SetState("online", null);
                break;
            case Wire.ServerEventTypes.Status when serverEvent.Read<Wire.ServerStatusDto>() is { } status:
                ApplyStatus(status);
                await RecomputeOwnershipAsync().ConfigureAwait(false);
                await PublishStatusAsync().ConfigureAwait(false);
                break;
            case Wire.ServerEventTypes.Segment:
                if (syncConfigStore.Read()?.Backend == SyncService.ServerBackend) syncService.RequestRun("remote");
                break;
            case Wire.ServerEventTypes.Login when serverEvent.Read<Wire.ServerLoginEvent>() is { } login:
                await PublishAsync(new ServerLoginProgress(ElectronIpcEventForwarder.ToDto(new SteamLoginProgressChanged(login.Type, login.Data)))).ConfigureAwait(false);
                break;
            case Wire.ServerEventTypes.Friends when serverEvent.Read<Wire.ServerFriendsEvent>() is { } friends:
                lock (_lock) _friends[friends.AccountName] = friends.Snapshot;
                if (!IsLoggedInLocally(friends.AccountName))
                    await PublishAsync(new ServerFriendsReceived(new FriendsChanged(friends.AccountName, friends.Snapshot))).ConfigureAwait(false);
                break;
        }
    }

    private void ApplyStatus(Wire.ServerStatusDto status)
    {
        lock (_lock)
        {
            _status = status;
            _statusReceivedAt = timeProvider.GetUtcNow().ToUnixTimeSeconds();
            var online = status.Accounts.Where(account => account.State == Wire.ServerAccountStates.Online).Select(account => account.AccountName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var stale in _friends.Keys.Where(name => !online.Contains(name)).ToList()) _friends.Remove(stale);
        }
    }

    private bool IsLoggedInLocally(string accountName)
        => sessions.GetLoggedInUsers().Contains(accountName, StringComparer.OrdinalIgnoreCase);

    #endregion

    #region 采集归属

    public bool IsLocalCollector(string accountName) => !IsRemoteCollecting(accountName);

    /// <summary>
    /// 服务端在采集：连着（或断开不久）、它已加入本机所在的保险库、并且为这个账号续的租约还没到期。
    /// 到期时间按「收到状态时的本机时间 + 服务端给的剩余时长」换算，不依赖两边时钟一致。
    /// </summary>
    private bool IsRemoteCollecting(string accountName)
    {
        Wire.ServerStatusDto? status;
        long receivedAt;
        lock (_lock)
        {
            status = _status;
            receivedAt = _statusReceivedAt;
        }
        return IsServerCollecting(status, receivedAt, timeProvider.GetUtcNow().ToUnixTimeSeconds(), syncConfigStore.Read(), accountName);
    }

    internal static bool IsServerCollecting(Wire.ServerStatusDto? status, long receivedAt, long now, SyncConfigFile? sync, string accountName)
    {
        if (status == null || !status.Sync.Joined) return false;
        if (sync?.Backend != SyncService.ServerBackend || sync.VaultId == null || sync.VaultId != status.Sync.VaultId) return false;
        var account = status.Accounts.FirstOrDefault(item => string.Equals(item.AccountName, accountName, StringComparison.OrdinalIgnoreCase));
        if (account?.LeaseExpiresAt is not { } expiresAt) return false;
        return now < receivedAt + (expiresAt - status.Now);
    }

    private async Task RecomputeOwnershipAsync()
    {
        try
        {
            var accounts = new HashSet<string>(sessions.GetLoggedInUsers(), StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                if (_status != null) accounts.UnionWith(_status.Accounts.Select(account => account.AccountName));
                accounts.UnionWith(_remoteOwned);
            }
            var changes = new List<CollectionOwnershipChanged>();
            foreach (var account in accounts)
            {
                var remote = IsRemoteCollecting(account);
                lock (_lock)
                {
                    if (remote ? _remoteOwned.Add(account) : _remoteOwned.Remove(account))
                        changes.Add(new CollectionOwnershipChanged(account, !remote));
                }
            }
            foreach (var change in changes)
            {
                logger.LogInformation("Collection for an account moved to the {Owner}", change.IsLocal ? "desktop" : "server");
                await PublishAsync(change).ConfigureAwait(false);
            }
            if (changes.Count > 0) await PublishStatusAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to recompute collection ownership");
        }
    }

    #endregion

    #region 操作

    public ServerLinkStatusDto GetStatus()
    {
        var connection = connectionStore.Read();
        Wire.ServerStatusDto? status;
        string state;
        string? error;
        lock (_lock)
        {
            status = _status;
            state = connection == null ? "disabled" : _state;
            error = connection == null ? null : _lastError;
        }
        var me = deviceService.CurrentDeviceId;
        return new ServerLinkStatusDto
        {
            Configured = connection != null,
            Url = connection?.BaseUri.ToString(),
            ServerId = connection?.ServerId,
            Insecure = connection != null && Wire.ServerProtocol.IsInsecure(connection.BaseUri),
            State = state,
            LastError = error,
            CanPersistToken = connectionStore.CanPersist,
            LastSeenAt = Interlocked.Read(ref _lastSeenAt) is > 0 and var seen ? seen : null,
            ServerVersion = status?.Version,
            DeviceId = me,
            Sync = status == null ? null : new ServerSyncInfoDto
            {
                Joined = status.Sync.Joined,
                VaultExists = status.Sync.VaultExists,
                VaultId = status.Sync.VaultId,
                LastSyncAt = status.Sync.LastSyncAt,
                LastError = status.Sync.LastError
            },
            Accounts = status?.Accounts.Select(account => new ServerAccountInfoDto
            {
                AccountName = account.AccountName,
                SteamId = account.SteamId,
                PersonaName = account.PersonaName,
                AvatarHash = account.AvatarHash,
                State = account.State is "online" or "connecting" or "offline" or "reauth" ? account.State : "offline",
                Remembered = account.Remembered,
                AutoLogin = account.AutoLogin,
                PersonaState = account.PersonaState,
                Collecting = IsRemoteCollecting(account.AccountName)
            }).ToList() ?? [],
            Devices = status?.Devices.Select(device => new ServerDeviceInfoDto
            {
                DeviceId = device.DeviceId,
                Name = device.Name,
                Platform = device.Platform,
                AppVersion = device.AppVersion,
                PairedAt = device.PairedAt,
                LastSeenAt = device.LastSeenAt,
                Online = device.Online,
                IsCurrent = device.DeviceId == me
            }).ToList() ?? [],
            LoginInProgress = status?.LoginInProgress ?? false
        };
    }

    public async Task<ServerOperationResultDto> PairAsync(ServerPairRequest request, CancellationToken cancellationToken = default)
    {
        var uri = Wire.ServerProtocol.NormalizeBaseUri(request.Url);
        if (uri == null) return Failed("invalidUrl");
        var code = IpcSecret.Decode(request.Code)?.Trim();
        if (string.IsNullOrEmpty(code)) return Failed("invalidCode");
        try
        {
            using var http = httpClientFactory.CreateClient(SyncService.HttpClientName);
            var client = new Wire.SteamStatServerClient(http, uri, null);
            await client.GetHealthAsync(cancellationToken).ConfigureAwait(false);
            var deviceId = await deviceService.EnsureCurrentAsync(cancellationToken).ConfigureAwait(false);
            var response = await client.PairAsync(new Wire.ServerPairRequest
            {
                Code = code,
                DeviceId = deviceId,
                DeviceName = Environment.MachineName,
                Platform = PlatformRuntime.PlatformName,
                AppVersion = environment.AppVersion
            }, cancellationToken).ConfigureAwait(false);
            connectionStore.Save(new ServerConnection(uri, response.Token, response.ServerId, timeProvider.GetUtcNow().ToUnixTimeSeconds()));
            logger.LogInformation("Paired with server {ServerId}", response.ServerId);
            Restart();
            return new ServerOperationResultDto { Success = true };
        }
        catch (Wire.ServerApiException exception)
        {
            logger.LogInformation("Pairing failed ({Kind})", exception.Kind);
            return Failed(exception.Kind == Wire.ServerApiErrorKind.Rejected ? "invalidCode" : ErrorOf(exception));
        }
    }

    public async Task<bool> UnpairAsync(CancellationToken cancellationToken = default)
    {
        var connection = connectionStore.Read();
        if (connection == null) return false;
        try
        {
            if (deviceService.CurrentDeviceId is { } me)
                await WithClientAsync(client => client.UnpairAsync(me, cancellationToken)).ConfigureAwait(false);
        }
        catch (Wire.ServerApiException exception)
        {
            logger.LogInformation("Could not remove this device from the server ({Kind}); forgetting it locally", exception.Kind);
        }
        connectionStore.Delete();
        if (syncConfigStore.Read()?.Backend == SyncService.ServerBackend)
            await syncService.DisableAsync(new SyncDisableRequest { ForgetCredentials = true }, cancellationToken).ConfigureAwait(false);
        Restart();
        await RecomputeOwnershipAsync().ConfigureAwait(false);
        await PublishStatusAsync().ConfigureAwait(false);
        return true;
    }

    public Task<ServerPairingCodeDto> CreatePairingCodeAsync(CancellationToken cancellationToken = default)
        => WithClientAsync(async client =>
        {
            var code = await client.CreatePairingCodeAsync(cancellationToken).ConfigureAwait(false);
            return new ServerPairingCodeDto { Code = code.Code, ExpiresAt = code.ExpiresAt };
        });

    public Task<bool> RemoveDeviceAsync(ServerDeviceRemoveRequest request, CancellationToken cancellationToken = default)
        => Quietly(() => WithClientAsync(async client =>
        {
            await client.UnpairAsync(request.DeviceId, cancellationToken).ConfigureAwait(false);
            return true;
        }));

    public async Task<ServerOperationResultDto> StartLoginAsync(ServerLoginStartRequest request, CancellationToken cancellationToken = default)
    {
        var password = request.Password == null ? null : IpcSecret.Decode(request.Password);
        if (request.Method == "credentials" && (string.IsNullOrWhiteSpace(request.AccountName) || string.IsNullOrEmpty(password))) return Failed("invalid");
        try
        {
            await WithClientAsync(client => client.StartLoginAsync(new Wire.ServerLoginStartRequest
            {
                Method = request.Method,
                AccountName = request.AccountName,
                Password = password,
                PersonaState = request.PersonaState
            }, cancellationToken)).ConfigureAwait(false);
            return new ServerOperationResultDto { Success = true };
        }
        catch (Wire.ServerApiException exception)
        {
            return Failed(exception.Code ?? ErrorOf(exception));
        }
    }

    public Task<bool> SendLoginInputAsync(ServerLoginInputRequest request, CancellationToken cancellationToken = default)
        => Quietly(() => WithClientAsync(async client =>
        {
            await client.SendLoginInputAsync(new Wire.ServerLoginInputRequest { Action = request.Action, Code = request.Code }, cancellationToken).ConfigureAwait(false);
            return true;
        }));

    public Task<bool> UpdateAccountAsync(ServerAccountUpdateRequest request, CancellationToken cancellationToken = default)
        => Quietly(() => WithClientAsync(async client =>
        {
            await client.UpdateAccountAsync(request.AccountName,
                new Wire.ServerAccountUpdateRequest { AutoLogin = request.AutoLogin, PersonaState = request.PersonaState }, cancellationToken).ConfigureAwait(false);
            return true;
        }));

    public Task<bool> RemoveAccountAsync(AccountNameRequest request, CancellationToken cancellationToken = default)
        => Quietly(() => WithClientAsync(async client =>
        {
            await client.RemoveAccountAsync(request.AccountName, cancellationToken).ConfigureAwait(false);
            return true;
        }));

    public async Task<ServerOperationResultDto> JoinSyncAsync(ServerSyncJoinRequest request, CancellationToken cancellationToken = default)
    {
        var passphrase = IpcSecret.Decode(request.Passphrase);
        if (string.IsNullOrEmpty(passphrase)) return Failed("invalid");
        return await JoinSyncWithPassphraseAsync(passphrase, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>本机把同步后端设为服务端并输入了口令时，顺带把服务端加入同一个保险库。</summary>
    public async Task<SyncSetupResultDto> SetupSyncAsync(SyncSetupRequest request, CancellationToken cancellationToken = default)
    {
        var result = await syncService.SetupAsync(request, cancellationToken).ConfigureAwait(false);
        if (!result.Success || request.Connection.Config.Backend != SyncService.ServerBackend) return result;
        if (IpcSecret.Decode(request.Passphrase) is { Length: > 0 } passphrase)
        {
            var join = await JoinSyncWithPassphraseAsync(passphrase, cancellationToken).ConfigureAwait(false);
            if (!join.Success) logger.LogWarning("The server did not join the sync vault ({Error})", join.Error);
        }
        return result;
    }

    private async Task<ServerOperationResultDto> JoinSyncWithPassphraseAsync(string passphrase, CancellationToken cancellationToken)
    {
        try
        {
            var response = await WithClientAsync(client => client.JoinSyncAsync(new Wire.ServerSyncJoinRequest { Passphrase = passphrase }, cancellationToken)).ConfigureAwait(false);
            return response.Success ? new ServerOperationResultDto { Success = true } : Failed(response.Error ?? "failed");
        }
        catch (Wire.ServerApiException exception)
        {
            return Failed(ErrorOf(exception));
        }
    }

    public async Task<ServerLogsDto> GetLogsAsync(ServerLogsRequest request, CancellationToken cancellationToken = default)
    {
        var lines = await WithClientAsync(client => client.GetLogsAsync(request.Limit, cancellationToken)).ConfigureAwait(false);
        return new ServerLogsDto
        {
            Lines = lines.Select(line => new ServerLogLineInfoDto
            {
                At = line.At,
                Level = line.Level is "warn" or "error" ? line.Level : "info",
                Category = line.Category,
                Message = line.Message
            }).ToList()
        };
    }

    /// <summary>好友快照 IPC：本机没登录、服务端登录着的账号用服务端的实时快照补上。</summary>
    public SteamFriendsResultDto MergeFriends(SteamFriendsResultDto local)
    {
        List<SteamFriendsSnapshot> remote;
        lock (_lock) remote = _friends.Values.ToList();
        if (remote.Count == 0) return local;
        var loggedIn = sessions.GetLoggedInUsers().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var accounts = local.Accounts.ToDictionary(account => account.AccountName, StringComparer.OrdinalIgnoreCase);
        foreach (var snapshot in remote.Where(snapshot => !loggedIn.Contains(snapshot.AccountName)))
        {
            if (accounts.TryGetValue(snapshot.AccountName, out var existing) && existing.LastUpdateTime > snapshot.LastUpdateTime) continue;
            accounts[snapshot.AccountName] = ElectronIpcEventForwarder.ToDto(new FriendsChanged(snapshot.AccountName, snapshot)).Data;
        }
        return local with { Accounts = accounts.Values.ToList() };
    }

    #endregion

    private async Task<T> WithClientAsync<T>(Func<Wire.SteamStatServerClient, Task<T>> action)
    {
        var connection = connectionStore.Read() ?? throw new Wire.ServerApiException(Wire.ServerApiErrorKind.Unauthorized, "Not paired.", code: "notPaired");
        using var http = httpClientFactory.CreateClient(SyncService.HttpClientName);
        return await action(new Wire.SteamStatServerClient(http, connection.BaseUri, connection.Token)).ConfigureAwait(false);
    }

    private async Task WithClientAsync(Func<Wire.SteamStatServerClient, Task> action)
        => await WithClientAsync(async client =>
        {
            await action(client).ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);

    private async Task<bool> Quietly(Func<Task<bool>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Wire.ServerApiException exception)
        {
            logger.LogInformation("Server request failed ({Kind})", exception.Kind);
            return false;
        }
    }

    private static string ErrorOf(Wire.ServerApiException exception) => exception.Code == "notPaired" ? "notPaired" : exception.Kind switch
    {
        Wire.ServerApiErrorKind.Unauthorized => "unauthorized",
        Wire.ServerApiErrorKind.Network => "unreachable",
        Wire.ServerApiErrorKind.Incompatible => "incompatible",
        Wire.ServerApiErrorKind.Rejected => exception.Code ?? "rejected",
        _ => "failed"
    };

    private static ServerOperationResultDto Failed(string error) => new() { Success = false, Error = error };

    private void SetState(string state, string? error)
    {
        bool changed;
        lock (_lock)
        {
            changed = _state != state || _lastError != error;
            _state = state;
            _lastError = error;
            if (state is "disabled" or "unauthorized") _status = null;
        }
        if (changed) _ = PublishStatusAsync();
    }

    private Task PublishStatusAsync() => PublishAsync(new ServerLinkChanged(GetStatus()));

    private async Task PublishAsync<T>(T message) where T : notnull
    {
        try
        {
            await eventBus.PublishAsync(message).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Failed to publish a server event");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        networkController.Changed -= OnNetworkChanged;
        _ownershipTimer?.Dispose();
        _lifetime.Cancel();
        try
        {
            await _loop.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
        {
        }
        _lifetime.Dispose();
        _wake.Dispose();
    }
}
