using System.Collections.Concurrent;
using SteamStat.Core.Events;
using SteamStat.Core.Features.Login;
using SteamStat.Core.Server;
using SteamStat.Core.Sessions;
using SteamStat.Core.Steam.Session;
using SteamStat.Server.Realtime;

namespace SteamStat.Server.Steam;

/// <summary>
/// 服务端上的 Steam 账号：登录中转（二维码 / 密码 + 令牌）、账号状态、采集租约，以及把好友快照推给在线的设备。
/// 登录总是「记住」并开启自动登录，默认隐身：服务端一直在线，不该让好友看到你 7x24 在线。
/// </summary>
internal sealed class ServerSteamAccounts(
    SteamLoginService loginService,
    ISteamSessionStatusProvider sessions,
    ISteamAccountIdentityProvider identities,
    ServerEventHub hub,
    TimeProvider timeProvider,
    ILogger<ServerSteamAccounts> logger) :
    IEventHandler<SteamLoginProgressChanged>,
    IEventHandler<FriendsChanged>,
    IEventHandler<SteamSessionReady>,
    IEventHandler<SteamSessionEnded>
{
    internal const int InvisiblePersonaState = 7;
    /// <summary>租约 3 分钟，每分钟随状态续一次：服务端断线两分钟后桌面端就会接管采集。</summary>
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(3);

    private readonly ConcurrentDictionary<string, SteamFriendsSnapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _dirtyFriends = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _loginLock = new();
    private ServerLoginEvent? _lastLogin;
    private Task _login = Task.CompletedTask;
    private int _statusDirty;

    public ServerLoginEvent? LastLogin
    {
        get
        {
            lock (_loginLock) return _lastLogin;
        }
    }

    public bool LoginInProgress => !_login.IsCompleted;

    public ServerLoginResultDto StartLogin(ServerLoginStartRequest request)
    {
        var persona = request.PersonaState is >= 0 and <= 7 ? request.PersonaState.Value : InvisiblePersonaState;
        lock (_loginLock)
        {
            if (!_login.IsCompleted) return new ServerLoginResultDto { Started = false, Error = "alreadyInProgress" };
            switch (request.Method)
            {
                case ServerLoginMethods.Qr:
                    _lastLogin = null;
                    _login = RunLoginAsync(() => loginService.LoginWithQR(true, persona), persona);
                    break;
                case ServerLoginMethods.Credentials when !string.IsNullOrWhiteSpace(request.AccountName) && !string.IsNullOrEmpty(request.Password):
                    _lastLogin = null;
                    var accountName = request.AccountName.Trim();
                    var password = request.Password;
                    _login = RunLoginAsync(() => loginService.LoginWithCredentials(accountName, password, true, persona), persona);
                    break;
                default:
                    return new ServerLoginResultDto { Started = false, Error = "invalid" };
            }
        }
        return new ServerLoginResultDto { Started = true };
    }

    public bool SendLoginInput(ServerLoginInputRequest request)
    {
        switch (request.Action)
        {
            case ServerLoginActions.Code when request.Code is { Length: > 0 and <= 16 } code:
                loginService.SubmitGuardCode(code.Trim());
                return true;
            case ServerLoginActions.Confirm:
                loginService.ConfirmDeviceLogin();
                return true;
            case ServerLoginActions.UseCode:
                loginService.SwitchToUseCodeLogin();
                return true;
            case ServerLoginActions.Cancel:
                loginService.CancelLogin();
                return true;
            default:
                return false;
        }
    }

    private async Task RunLoginAsync(Func<Task<SteamLoginResult>> login, int persona)
    {
        await Task.Yield();
        try
        {
            var result = await login().ConfigureAwait(false);
            if (!result.Success || result.AccountName == null) return;
            var token = loginService.GetSavedTokens().FirstOrDefault(item => string.Equals(item.AccountName, result.AccountName, StringComparison.OrdinalIgnoreCase));
            if (token != null) await loginService.UpdateSavedTokenOptions(token.Id, autoLoginEnabled: true, persona).ConfigureAwait(false);
            logger.LogInformation("Server signed in to Steam as {AccountName}", result.AccountName);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Server Steam login crashed");
        }
        finally
        {
            MarkStatusDirty();
        }
    }

    public async Task<bool> UpdateAccountAsync(string accountName, ServerAccountUpdateRequest request)
    {
        var token = FindToken(accountName);
        if (token == null) return false;
        var persona = request.PersonaState is >= 0 and <= 7 ? request.PersonaState : token.LoginPersonaState;
        var updated = await loginService.UpdateSavedTokenOptions(token.Id, request.AutoLogin ?? token.AutoLoginEnabled, persona).ConfigureAwait(false);
        if (request.PersonaState is >= 0 and <= 7 && loginService.GetLoggedInUsers().Contains(token.AccountName, StringComparer.OrdinalIgnoreCase))
            loginService.SetUserPersonaState(token.AccountName, request.PersonaState.Value);
        if (request.AutoLogin == true && !loginService.GetLoggedInUsers().Contains(token.AccountName, StringComparer.OrdinalIgnoreCase))
            _ = loginService.LoginWithToken(token.Id);
        MarkStatusDirty();
        return updated;
    }

    public async Task<bool> RemoveAccountAsync(string accountName)
    {
        var token = FindToken(accountName);
        var online = loginService.GetLoggedInUsers().FirstOrDefault(user => string.Equals(user, accountName, StringComparison.OrdinalIgnoreCase));
        if (online != null) await loginService.LogoutUser(online).ConfigureAwait(false);
        if (token != null) await loginService.DeleteSavedToken(token.Id).ConfigureAwait(false);
        _snapshots.TryRemove(accountName, out _);
        MarkStatusDirty();
        return token != null || online != null;
    }

    private SteamLoginTokenSummary? FindToken(string accountName)
        => loginService.GetSavedTokens().FirstOrDefault(item => string.Equals(item.AccountName, accountName, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<ServerSteamAccountDto> GetAccounts()
    {
        var now = timeProvider.GetUtcNow();
        var statuses = sessions.GetSessionStatuses().ToDictionary(item => item.AccountName, StringComparer.OrdinalIgnoreCase);
        var tokens = loginService.GetSavedTokens();
        var names = tokens.Select(token => token.AccountName).Concat(statuses.Keys).Distinct(StringComparer.OrdinalIgnoreCase);
        return names.Select(name =>
            {
                statuses.TryGetValue(name, out var status);
                var token = tokens.FirstOrDefault(item => string.Equals(item.AccountName, name, StringComparison.OrdinalIgnoreCase));
                _snapshots.TryGetValue(name, out var snapshot);
                var state = status?.State switch
                {
                    SteamSessionState.Ready => ServerAccountStates.Online,
                    SteamSessionState.Connecting or SteamSessionState.Authenticating or SteamSessionState.Reconnecting or SteamSessionState.ReconnectWaiting => ServerAccountStates.Connecting,
                    SteamSessionState.ReauthenticationRequired => ServerAccountStates.Reauth,
                    _ => token?.ExpiresAt is { } expires && expires <= now.ToUnixTimeSeconds() ? ServerAccountStates.Reauth : ServerAccountStates.Offline
                };
                return new ServerSteamAccountDto
                {
                    AccountName = name,
                    SteamId = identities.TryGetSteamId(name, out var steamId) ? steamId.ToString() : snapshot?.CurrentUser.SteamId is { Length: > 0 } id ? id : null,
                    PersonaName = snapshot?.CurrentUser.PersonaName is { Length: > 0 } persona ? persona : null,
                    AvatarHash = snapshot?.CurrentUser.AvatarHash is { Length: > 0 } avatar ? avatar : null,
                    State = state,
                    Remembered = token != null,
                    AutoLogin = token?.AutoLoginEnabled ?? false,
                    PersonaState = status?.PersonaState ?? token?.LoginPersonaState,
                    LeaseExpiresAt = state == ServerAccountStates.Online ? now.Add(LeaseDuration).ToUnixTimeSeconds() : null
                };
            })
            .OrderBy(account => account.AccountName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyCollection<SteamFriendsSnapshot> Snapshots => _snapshots.Values.ToList();

    public Task HandleAsync(SteamLoginProgressChanged message, CancellationToken cancellationToken)
    {
        var login = new ServerLoginEvent(message.Type, message.Data);
        lock (_loginLock) _lastLogin = login;
        hub.Broadcast(ServerEventTypes.Login, login);
        if (message.Type is "success" or "error" or "cancelled") MarkStatusDirty();
        return Task.CompletedTask;
    }

    public Task HandleAsync(FriendsChanged message, CancellationToken cancellationToken)
    {
        _snapshots[message.AccountName] = message.Data;
        _dirtyFriends[message.AccountName] = 0;
        return Task.CompletedTask;
    }

    public Task HandleAsync(SteamSessionReady message, CancellationToken cancellationToken)
    {
        MarkStatusDirty();
        return Task.CompletedTask;
    }

    public Task HandleAsync(SteamSessionEnded message, CancellationToken cancellationToken)
    {
        _snapshots.TryRemove(message.AccountName, out _);
        MarkStatusDirty();
        return Task.CompletedTask;
    }

    public void MarkStatusDirty() => Interlocked.Exchange(ref _statusDirty, 1);

    internal bool TakeStatusDirty() => Interlocked.Exchange(ref _statusDirty, 0) == 1;

    /// <summary>好友快照合并推送：同一账号两秒内的多次变化只推最新的一份。</summary>
    internal void FlushFriends()
    {
        foreach (var accountName in _dirtyFriends.Keys)
        {
            if (!_dirtyFriends.TryRemove(accountName, out _) || !_snapshots.TryGetValue(accountName, out var snapshot)) continue;
            hub.Broadcast(ServerEventTypes.Friends, new ServerFriendsEvent(accountName, snapshot));
        }
    }
}
