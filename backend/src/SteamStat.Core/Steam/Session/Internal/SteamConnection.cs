using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using SteamKit2;
using SteamKit2.Authentication;
using SteamKit2.Internal;
using SteamStat.Core.Http;
using SteamStat.Core.Sessions;
using SteamStat.Core.Steam.Gateway.Internal;
using SteamKitUser = SteamKit2.SteamUser;

namespace SteamStat.Core.Steam.Session.Internal;

internal interface ISteamConnection : ISteamSession, IAsyncDisposable
{
    bool IsConnected { get; }
    Task<SteamConnectionEnd> Ended { get; }
    Task ConnectAsync(CancellationToken cancellationToken);
    Task<SteamAuthenticationResult> AuthenticateWithCredentialsAsync(
        string username,
        string password,
        bool persistent,
        string? guardData,
        ISteamGuardInteraction guardInteraction,
        CancellationToken cancellationToken);
    Task<SteamAuthenticationResult> AuthenticateWithQrAsync(
        bool persistent,
        Action<string> challengeChanged,
        CancellationToken cancellationToken);
    Task<EResult> LogOnAsync(
        string accountName,
        string refreshToken,
        bool rememberPassword,
        EPersonaState personaState,
        CancellationToken cancellationToken);
    bool SetPersonaState(EPersonaState state);
    Task StopAsync();
}

internal readonly record struct SteamConnectionEnd(EResult? Result = null, Exception? Fault = null);

/// <summary>
/// 登录后 CM 主动推送的许可证列表（含创建时间），用于推算游戏入库时间。
/// </summary>
internal interface ISteamLicenseHolder
{
    IReadOnlyList<SteamApps.LicenseListCallback.License>? Licenses { get; }
}

internal interface ISteamConnectionFactory
{
    ISteamConnection Create(long generation);
}

internal sealed class SteamConnectionFactory : ISteamConnectionFactory
{
    private static readonly Lazy<(uint Id, Mutex Reservation)> ProcessLoginId = new(ReserveLoginId);
    private static int _debugLogHooked;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly SteamNetworkProxy? _proxy;
    private readonly IWebProxy? _webSocketProxy;
    private readonly bool _cnTimeouts;
    // 按（传输协议, 连接超时）缓存配置：同一配置共享 SteamKit 的 CM 服务器列表，避免每次重连都重新拉目录
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(bool WebSocket, bool LongTimeout), SteamConfiguration> _configurations = new();

    public SteamConnectionFactory(
        ILoggerFactory loggerFactory,
        SteamNetworkProxy? proxy = null,
        SteamAccessOptions? accessOptions = null)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<SteamConnectionFactory>();
        _proxy = proxy;
        _webSocketProxy = proxy != null ? SteamNetworkProxy.ForWebSockets(proxy) : null;
        _cnTimeouts = accessOptions?.CnOptimizedTimeouts ?? false;
        if (Interlocked.CompareExchange(ref _debugLogHooked, 1, 0) != 0) return;
        var logger = loggerFactory.CreateLogger("SteamKit2");
        DebugLog.Enabled = true;
        DebugLog.AddListener((category, message) =>
            logger.LogDebug("SteamKit2 {Category}: {Message}", category, message));
    }

    public ISteamConnection Create(long generation)
    {
        var webSocket = _proxy != null && SteamCmTransportSelector.PreferWebSocket(_proxy);
        var longTimeout = _cnTimeouts || (_proxy?.Profile.CnOptimized ?? false);
        var configuration = _configurations.GetOrAdd((webSocket, longTimeout), key => CreateConfiguration(key.WebSocket, key.LongTimeout));
        _logger.LogDebug(
            "Creating Steam CM connection generation {Generation} over {Transport}",
            generation, webSocket ? "WebSocket" : "TCP");
        return new SteamConnection(configuration, generation, ProcessLoginId.Value.Id, _loggerFactory.CreateLogger<SteamConnection>());
    }

    // CM 只接受 32 位 LoginID。进程终身保留互斥量句柄，确保共享此系统命名空间的实例不会选中同一个值。
    private static (uint Id, Mutex Reservation) ReserveLoginId()
    {
        var options = new NamedWaitHandleOptions { CurrentUserOnly = false, CurrentSessionOnly = false };
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        while (true)
        {
            RandomNumberGenerator.Fill(bytes);
            var id = BitConverter.ToUInt32(bytes);
            if (id == 0) continue;
            var reservation = new Mutex(false, $"SteamStat.CmLoginId.{id:x8}", options, out var created);
            if (created) return (id, reservation);
            reservation.Dispose();
        }
    }

    // 在 SteamKit 默认标志之外请求 RichPresence，让好友列表首次下发与后续推送都携带游戏内状态，
    // 不必只依赖 ClientRichPresenceRequest 轮询。
    // TCP 直连不经代理。WebAPI 和 CM WebSocket 使用同一动态代理。
    private SteamConfiguration CreateConfiguration(bool webSocket, bool longTimeout)
        => SteamConfiguration.Create(builder =>
        {
            builder.WithDefaultPersonaStateFlags(
                    EClientPersonaStateFlag.PlayerName
                    | EClientPersonaStateFlag.Presence
                    | EClientPersonaStateFlag.SourceID
                    | EClientPersonaStateFlag.GameExtraInfo
                    | EClientPersonaStateFlag.LastSeen
                    | EClientPersonaStateFlag.RichPresence)
                .WithProtocolTypes(webSocket ? ProtocolTypes.WebSocket : ProtocolTypes.Tcp)
                .WithConnectionTimeout(longTimeout
                    ? SteamNetworkTuning.CnCmConnectionTimeout
                    : SteamNetworkTuning.DefaultCmConnectionTimeout);
            if (_proxy != null)
                builder.WithHttpClientFactory(purpose =>
                {
                    var client = new HttpClient(new SocketsHttpHandler
                    {
                        Proxy = purpose == HttpClientPurpose.CMWebSocket ? _webSocketProxy : _proxy
                    });
                    var version = typeof(SteamConfiguration).Assembly.GetName().Version?.ToString(3);
                    client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SteamKit", version));
                    return client;
                });
        });
}

internal sealed class SteamConnection : ISteamConnection, ISteamLicenseHolder
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(30);
    private readonly object _lifecycleLock = new();
    private readonly CancellationTokenSource _pumpCancellation = new();
    private readonly List<IDisposable> _subscriptions = [];
    private readonly ILogger<SteamConnection> _logger;
    private readonly TaskCompletionSource<bool> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<SteamConnectionEnd> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task _pumpTask;
    private Task? _stopTask;
    private bool _isConnected;
    private bool _stopping;
    private IReadOnlyList<SteamApps.LicenseListCallback.License>? _licenses;

    public SteamConnection(SteamConfiguration configuration, long generation, uint loginId, ILogger<SteamConnection> logger)
    {
        Generation = generation;
        LoginId = loginId;
        _logger = logger;
        Client = new SteamClient(configuration);
        Client.AddHandler(new SteamRichPresenceHandler());
        Client.AddHandler(new PersonaStateRichPresenceHandler());
        Client.AddHandler(new PlayerNicknameListHandler());
        Client.AddHandler(new SteamLevelsHandler(logger));
        Client.AddHandler(new AchievementUserStatsProtocolHandler());
        Callbacks = new CallbackManager(Client);
        _subscriptions.Add(Callbacks.Subscribe<SteamClient.ConnectedCallback>(_ =>
        {
            _isConnected = true;
            _connected.TrySetResult(true);
        }));
        // SteamKit 清理登录状态后套接字可能仍然打开，因此登出回调本身就结束会话。
        _subscriptions.Add(Callbacks.Subscribe<SteamKitUser.LoggedOffCallback>(callback => End(new(Result: callback.Result))));
        _subscriptions.Add(Callbacks.Subscribe<SteamClient.DisconnectedCallback>(_ => End(default)));
        var friends = Client.GetHandler<SteamFriends>();
        _subscriptions.Add(Callbacks.Subscribe<SteamKitUser.AccountInfoCallback>(_ =>
            friends?.SetPersonaState(_logOnPersonaState)));
        _subscriptions.Add(Callbacks.Subscribe<SteamApps.LicenseListCallback>(callback =>
        {
            if (callback.Result == EResult.OK)
                Volatile.Write(ref _licenses, callback.LicenseList.ToArray());
        }));
        _pumpTask = PumpCallbacksAsync();
    }

    // 登录成功时直接上报的状态。不能先设一个默认值再改，否则设为隐身的账号也会短暂上线
    private EPersonaState _logOnPersonaState = EPersonaState.Online;

    public long Generation { get; }
    internal uint LoginId { get; }
    public IReadOnlyList<SteamApps.LicenseListCallback.License>? Licenses => Volatile.Read(ref _licenses);
    public bool IsConnected => Volatile.Read(ref _isConnected);
    public SteamClient Client { get; }
    public CallbackManager Callbacks { get; }
    public Task<SteamConnectionEnd> Ended => _ended.Task;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        Client.Connect();
        if (!await _connected.Task.WaitAsync(OperationTimeout, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("Failed to connect to Steam servers.");
    }

    public async Task<SteamAuthenticationResult> AuthenticateWithCredentialsAsync(
        string username,
        string password,
        bool persistent,
        string? guardData,
        ISteamGuardInteraction guardInteraction,
        CancellationToken cancellationToken)
    {
        using var authenticator = new GuardInteractionAdapter(guardInteraction);
        var session = await Client.Authentication.BeginAuthSessionViaCredentialsAsync(new AuthSessionDetails
        {
            Username = username,
            Password = password,
            IsPersistentSession = persistent,
            GuardData = guardData,
            Authenticator = authenticator,
            PlatformType = EAuthTokenPlatformType.k_EAuthTokenPlatformType_SteamClient
        }).ConfigureAwait(false);
        var result = await session.PollingWaitForResultAsync(cancellationToken).ConfigureAwait(false);
        return new SteamAuthenticationResult(
            result.AccountName, result.AccessToken, result.RefreshToken,
            string.IsNullOrEmpty(result.NewGuardData) ? guardData : result.NewGuardData);
    }

    public async Task<SteamAuthenticationResult> AuthenticateWithQrAsync(
        bool persistent,
        Action<string> challengeChanged,
        CancellationToken cancellationToken)
    {
        var session = await Client.Authentication.BeginAuthSessionViaQRAsync(new AuthSessionDetails
        {
            IsPersistentSession = persistent,
            PlatformType = EAuthTokenPlatformType.k_EAuthTokenPlatformType_SteamClient
        }).ConfigureAwait(false);
        session.ChallengeURLChanged = () => challengeChanged(session.ChallengeURL);
        challengeChanged(session.ChallengeURL);
        var result = await session.PollingWaitForResultAsync(cancellationToken).ConfigureAwait(false);
        return new SteamAuthenticationResult(
            result.AccountName, result.AccessToken, result.RefreshToken,
            string.IsNullOrEmpty(result.NewGuardData) ? null : result.NewGuardData);
    }

    public async Task<EResult> LogOnAsync(
        string accountName,
        string refreshToken,
        bool rememberPassword,
        EPersonaState personaState,
        CancellationToken cancellationToken)
    {
        _logOnPersonaState = personaState;
        var loggedOn = new TaskCompletionSource<EResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = AddSubscription(
            Callbacks.Subscribe<SteamKitUser.LoggedOnCallback>(callback => loggedOn.TrySetResult(callback.Result)));
        Client.GetHandler<SteamKitUser>()?.LogOn(new SteamKitUser.LogOnDetails
        {
            Username = accountName,
            AccessToken = refreshToken,
            LoginID = LoginId,
            ShouldRememberPassword = rememberPassword
        });
        var completed = await Task.WhenAny(loggedOn.Task, Ended)
            .WaitAsync(OperationTimeout, cancellationToken).ConfigureAwait(false);
        if (completed == Ended) return (await Ended.ConfigureAwait(false)).Result ?? EResult.ServiceUnavailable;
        return await loggedOn.Task.ConfigureAwait(false);
    }

    public bool SetPersonaState(EPersonaState state)
    {
        var friends = Client.GetHandler<SteamFriends>();
        if (friends == null) return false;
        friends.SetPersonaState(state);
        return true;
    }

    public Task StopAsync()
    {
        lock (_lifecycleLock) return _stopTask ??= StopCoreAsync();
    }

    private IDisposable AddSubscription(IDisposable subscription)
    {
        lock (_lifecycleLock)
        {
            if (!_stopping)
            {
                _subscriptions.Add(subscription);
                return new SubscriptionLease(this, subscription);
            }
        }
        subscription.Dispose();
        return EmptyDisposable.Instance;
    }

    private void RemoveSubscription(IDisposable subscription)
    {
        lock (_lifecycleLock) _subscriptions.Remove(subscription);
        subscription.Dispose();
    }

    private void End(SteamConnectionEnd end)
    {
        Volatile.Write(ref _isConnected, false);
        _connected.TrySetResult(false);
        _ended.TrySetResult(end);
    }

    private async Task PumpCallbacksAsync()
    {
        try
        {
            while (!_pumpCancellation.IsCancellationRequested)
                await Callbacks.RunWaitCallbackAsync(_pumpCancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_pumpCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Steam callback pump failed for generation {Generation}", Generation);
            End(new(Fault: exception));
        }
    }

    private async Task StopCoreAsync()
    {
        IDisposable[] subscriptions;
        lock (_lifecycleLock)
        {
            _stopping = true;
            subscriptions = _subscriptions.ToArray();
            _subscriptions.Clear();
        }
        foreach (var subscription in subscriptions)
        {
            try { subscription.Dispose(); } catch { }
        }
        try { await _pumpCancellation.CancelAsync().ConfigureAwait(false); } catch { }
        try { Client.Disconnect(); } catch { }
        End(default);
        try { await _pumpTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException) { }
        _pumpCancellation.Dispose();
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private sealed class GuardInteractionAdapter(ISteamGuardInteraction interaction) : IAuthenticator, IDisposable
    {
        public Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect)
            => interaction.GetDeviceCodeAsync(previousCodeWasIncorrect);
        public Task<string> GetEmailCodeAsync(string email, bool previousCodeWasIncorrect)
            => interaction.GetEmailCodeAsync(email, previousCodeWasIncorrect);
        public Task<bool> AcceptDeviceConfirmationAsync()
            => interaction.AcceptDeviceConfirmationAsync();
        public void Dispose() { }
    }

    private sealed class SubscriptionLease(SteamConnection owner, IDisposable subscription) : IDisposable
    {
        private IDisposable? _subscription = subscription;
        public void Dispose()
        {
            var value = Interlocked.Exchange(ref _subscription, null);
            if (value != null) owner.RemoveSubscription(value);
        }
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static EmptyDisposable Instance { get; } = new();
        public void Dispose() { }
    }
}
