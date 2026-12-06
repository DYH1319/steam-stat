namespace SteamStat.Contracts.Ipc;

// ---------------------------------------------------------------------------
// 自建服务端：配对、状态、在服务端登录 Steam、把服务端加入同步。
// 配对码、密码、同步口令经渲染层编码为「s1:」+ Base64；设备令牌只在 Host，不回传给渲染层。
// ---------------------------------------------------------------------------

public sealed record ServerLinkStatusDto
{
    public required bool Configured { get; init; }
    [IpcOptional] public string? Url { get; init; }
    [IpcOptional] public string? ServerId { get; init; }
    /// <summary>明文 http（只允许局域网 / 本机地址）。</summary>
    public required bool Insecure { get; init; }
    /// <summary>disabled：没有配对；connecting：正在连接实时通道；online：已连接；offline：连不上（自动重试）；
    /// unauthorized：令牌被吊销，需要重新配对；incompatible：服务端版本不兼容。</summary>
    [IpcStringValues("disabled", "connecting", "online", "offline", "unauthorized", "incompatible")]
    public required string State { get; init; }
    [IpcOptional] public string? LastError { get; init; }
    /// <summary>本机能否安全保存设备令牌（Linux 没有密钥环时为 false，重启后要重新配对）。</summary>
    public required bool CanPersistToken { get; init; }
    [IpcOptional, IpcNumber] public long? LastSeenAt { get; init; }
    [IpcOptional] public string? ServerVersion { get; init; }
    [IpcOptional] public string? DeviceId { get; init; }
    [IpcOptional] public ServerSyncInfoDto? Sync { get; init; }
    public required IReadOnlyList<ServerAccountInfoDto> Accounts { get; init; }
    public required IReadOnlyList<ServerDeviceInfoDto> Devices { get; init; }
    public required bool LoginInProgress { get; init; }
}

public sealed record ServerSyncInfoDto
{
    /// <summary>服务端已用同步口令加入保险库（参与同步，好友档案经同步到达各设备）。</summary>
    public required bool Joined { get; init; }
    public required bool VaultExists { get; init; }
    [IpcOptional] public string? VaultId { get; init; }
    [IpcOptional, IpcNumber] public long? LastSyncAt { get; init; }
    [IpcOptional] public string? LastError { get; init; }
}

public sealed record ServerAccountInfoDto
{
    public required string AccountName { get; init; }
    [IpcOptional] public string? SteamId { get; init; }
    [IpcOptional] public string? PersonaName { get; init; }
    [IpcOptional] public string? AvatarHash { get; init; }
    [IpcStringValues("online", "connecting", "offline", "reauth")] public required string State { get; init; }
    public required bool Remembered { get; init; }
    public required bool AutoLogin { get; init; }
    [IpcOptional] public int? PersonaState { get; init; }
    /// <summary>服务端正在为这个账号记录好友档案（采集租约有效），本机只看不记。</summary>
    public required bool Collecting { get; init; }
}

public sealed record ServerDeviceInfoDto
{
    public required string DeviceId { get; init; }
    public required string Name { get; init; }
    [IpcOptional] public string? Platform { get; init; }
    [IpcOptional] public string? AppVersion { get; init; }
    [IpcNumber] public required long PairedAt { get; init; }
    [IpcOptional, IpcNumber] public long? LastSeenAt { get; init; }
    public required bool Online { get; init; }
    public required bool IsCurrent { get; init; }
}

public sealed record ServerPairRequest
{
    [IpcMaxLength(2048)] public required string Url { get; init; }
    /// <summary>配对码或管理令牌（s1: 编码）。</summary>
    [IpcMaxLength(4096)] public required string Code { get; init; }
}

public sealed record ServerOperationResultDto
{
    public required bool Success { get; init; }
    /// <summary>invalidUrl / invalidCode / unreachable / unauthorized / incompatible / notPaired / wrongPassphrase / weakPassphrase / failed 等</summary>
    [IpcOptional] public string? Error { get; init; }
}

public sealed record ServerPairingCodeDto
{
    public required string Code { get; init; }
    [IpcNumber] public required long ExpiresAt { get; init; }
}

public sealed record ServerLoginStartRequest
{
    [IpcStringValues("qr", "credentials")] public required string Method { get; init; }
    [IpcOptional, IpcMaxLength(64)] public string? AccountName { get; init; }
    /// <summary>s1: 编码。</summary>
    [IpcOptional, IpcMaxLength(4096)] public string? Password { get; init; }
    [IpcOptional, IpcRange(0, 7)] public int? PersonaState { get; init; }
}

public sealed record ServerLoginInputRequest
{
    [IpcStringValues("code", "confirm", "useCode", "cancel")] public required string Action { get; init; }
    [IpcOptional, IpcMaxLength(16)] public string? Code { get; init; }
}

public sealed record ServerAccountUpdateRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcOptional] public bool? AutoLogin { get; init; }
    [IpcOptional, IpcRange(0, 7)] public int? PersonaState { get; init; }
}

public sealed record ServerDeviceRemoveRequest
{
    [IpcMaxLength(64)] public required string DeviceId { get; init; }
}

public sealed record ServerSyncJoinRequest
{
    /// <summary>同步口令（s1: 编码）。</summary>
    [IpcMaxLength(4096)] public required string Passphrase { get; init; }
}

public sealed record ServerLogsRequest
{
    [IpcRange(1, 2000)] public required int Limit { get; init; }
}

public sealed record ServerLogsDto
{
    public required IReadOnlyList<ServerLogLineInfoDto> Lines { get; init; }
}

public sealed record ServerLogLineInfoDto
{
    [IpcNumber] public required long At { get; init; }
    [IpcStringValues("info", "warn", "error")] public required string Level { get; init; }
    public required string Category { get; init; }
    public required string Message { get; init; }
}
