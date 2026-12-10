using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteamStat.Contracts.Ipc;

public sealed record SteamAppImagesRequest
{
    public required IReadOnlyList<uint> AppIds { get; init; }
    [IpcOptional, IpcStringValues("english", "schinese")] public string? Language { get; init; }
}

[IpcTypeName("SteamAppImages")]
public sealed record SteamAppImagesDto(
    [property: IpcNumber] long AppId,
    IReadOnlyList<string> Capsule,
    IReadOnlyList<string> Header,
    IReadOnlyList<string> Cover,
    IReadOnlyList<string> Hero,
    bool Retryable);

public sealed record GlobalStatusDto
{
    public required int Id { get; init; }
    [IpcOptional] public string? SteamPath { get; init; }
    [IpcOptional] public string? SteamExePath { get; init; }
    [IpcOptional] public int? SteamPid { get; init; }
    [IpcOptional] public string? SteamClientDllPath { get; init; }
    [IpcOptional] public string? SteamClientDll64Path { get; init; }
    [IpcOptional] public string? ActiveUserSteamId { get; init; }
    [IpcOptional] public int? RunningAppId { get; init; }
    public required int RefreshTime { get; init; }
    [IpcOptional] public int? SteamUserRefreshTime { get; init; }
    [IpcOptional] public int? SteamAppRefreshTime { get; init; }
}

public sealed record SteamUserDto
{
    public required int Id { get; init; }
    public required string SteamId { get; init; }
    public required int AccountId { get; init; }
    public required string AccountName { get; init; }
    [IpcOptional] public string? PersonaName { get; init; }
    [IpcOptional] public bool? RememberPassword { get; init; }
    [IpcOptional] public bool? WantsOfflineMode { get; init; }
    [IpcOptional] public bool? SkipOfflineModeWarning { get; init; }
    [IpcOptional] public bool? AllowAutoLogin { get; init; }
    [IpcOptional] public bool? MostRecent { get; init; }
    [IpcOptional] public int? Timestamp { get; init; }
    [IpcOptional] public string? AvatarFull { get; init; }
    [IpcOptional] public string? AvatarMedium { get; init; }
    [IpcOptional] public string? AvatarSmall { get; init; }
    [IpcOptional] public string? AnimatedAvatar { get; init; }
    [IpcOptional] public string? AvatarFrame { get; init; }
    [IpcOptional] public int? Level { get; init; }
    [IpcOptional] public string? LevelClass { get; init; }
}

public sealed record ChangeSteamUserRequest
{
    public required int Id { get; init; }
    public required string SteamId { get; init; }
    public required int AccountId { get; init; }
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcOptional] public string? PersonaName { get; init; }
    [IpcOptional] public bool? RememberPassword { get; init; }
    [IpcOptional] public bool? WantsOfflineMode { get; init; }
    [IpcOptional] public bool? SkipOfflineModeWarning { get; init; }
    [IpcOptional] public bool? AllowAutoLogin { get; init; }
    [IpcOptional] public bool? MostRecent { get; init; }
    [IpcOptional] public int? Timestamp { get; init; }
    [IpcOptional] public string? AvatarFull { get; init; }
    [IpcOptional] public string? AvatarMedium { get; init; }
    [IpcOptional] public string? AvatarSmall { get; init; }
    [IpcOptional] public string? AnimatedAvatar { get; init; }
    [IpcOptional] public string? AvatarFrame { get; init; }
    [IpcOptional] public int? Level { get; init; }
    [IpcOptional] public string? LevelClass { get; init; }
    [IpcOptional] public bool? OfflineMode { get; init; }
    [IpcOptional, IpcRange(0, 7)] public int? PersonaState { get; init; }
}

public sealed record SteamAppsQueryRequest
{
    [IpcOptional, IpcStringValues("appId", "name", "installDir", "appOnDisk")]
    public string? SortField { get; init; }
    [IpcOptional, IpcStringValues("asc", "desc")] public string? SortOrder { get; init; }
    [IpcOptional] public bool? FilterInstalled { get; init; }
}

public sealed record SteamAppDto
{
    public required int Id { get; init; }
    public required int AppId { get; init; }
    [IpcOptional] public string? Name { get; init; }
    public required string NameLocalized { get; init; }
    public required bool Installed { get; init; }
    [IpcOptional] public string? InstallDir { get; init; }
    [IpcOptional] public string? InstallDirPath { get; init; }
    [IpcOptional, IpcNumber] public long? AppOnDisk { get; init; }
    [IpcOptional, IpcNumber] public long? AppOnDiskReal { get; init; }
    public required bool IsRunning { get; init; }
    [IpcOptional] public string? Type { get; init; }
    [IpcOptional] public string? Developer { get; init; }
    [IpcOptional] public string? Publisher { get; init; }
    [IpcOptional] public int? SteamReleaseDate { get; init; }
    [IpcOptional] public bool? IsFreeApp { get; init; }
}

public sealed record RunningAppsDto(IReadOnlyList<SteamAppDto> Apps, [property: IpcNumber] long LastUpdateTime);

public sealed record UseAppRecordsQueryRequest
{
    [IpcOptional] public IReadOnlyList<string>? SteamIds { get; init; }
    [IpcOptional] public int? StartDate { get; init; }
    [IpcOptional] public int? EndDate { get; init; }
}

public sealed record UseAppRecordDto
{
    public required int AppId { get; init; }
    public required string SteamId { get; init; }
    public required int StartTime { get; init; }
    public required int EndTime { get; init; }
    public required int Duration { get; init; }
    public required int IdleDuration { get; init; }
    [IpcOptional] public int? ForegroundDuration { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    [IpcOptional] public string? AppNameLocalized { get; init; }
    [IpcOptional] public string? UserPersonaName { get; init; }
    /// <summary>会话自动标签（位标记，见 SessionTags），还没打标时为 0。</summary>
    [IpcOptional] public int? AutoTags { get; init; }
}

public sealed record CurrentSessionDto
{
    public required int AppId { get; init; }
    public required string SteamId { get; init; }
    public required int StartTime { get; init; }
    [IpcOptional] public int? LastHeartbeat { get; init; }
    public required int IdleDuration { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    [IpcOptional] public string? UserPersonaName { get; init; }
    [IpcOptional] public string? DeviceId { get; init; }
    [IpcOptional] public string? DeviceName { get; init; }
}

public sealed record UseAppRecordsDto(
    IReadOnlyList<UseAppRecordDto> Records,
    [property: IpcNumber] long LastUpdateTime);

public sealed record SteamLoginCredentialsRequest
{
    [IpcMaxLength(64)] public required string Username { get; init; }
    [IpcMaxLength(1024)] public required string Password { get; init; }
    public required bool RememberMe { get; init; }
    [IpcOptional] public int? PersonaState { get; init; }
}

public sealed record SteamLoginQrRequest
{
    public required bool RememberMe { get; init; }
    [IpcOptional] public int? PersonaState { get; init; }
}

public sealed record SteamLoginTokenRequest
{
    [IpcRange(1, int.MaxValue)] public required int TokenId { get; init; }
}

public sealed record SteamLoginGuardCodeRequest
{
    [IpcMaxLength(32)] public required string Code { get; init; }
}

public sealed record AccountNameRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
}

public sealed record SteamLoginTokenDeleteRequest
{
    [IpcRange(1, int.MaxValue)] public required int Id { get; init; }
}

public sealed record SteamPersonaStateRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcRange(0, 7)] public required int PersonaState { get; init; }
}

public sealed record SteamLoginResultDto
{
    public required bool Success { get; init; }
    [IpcOptional] public string? AccountName { get; init; }
    [IpcOptional] public string? Error { get; init; }
    [IpcOptional] public string? ErrorCode { get; init; }
}

public sealed record SteamLoginTokenOptionsUpdateRequest
{
    [IpcRange(1, int.MaxValue)] public required int Id { get; init; }
    public required bool AutoLoginEnabled { get; init; }
    [IpcOptional, IpcRange(0, 7)] public int? LoginPersonaState { get; init; }
}

public sealed record SteamLoginTokenDto
{
    public required int Id { get; init; }
    public required string AccountName { get; init; }
    public required int CreatedAt { get; init; }
    [IpcOptional, IpcNumber] public long? ExpiresAt { get; init; }
    [IpcOptional] public string? Aud { get; init; }
    public required bool AutoLoginEnabled { get; init; }
    [IpcOptional, IpcRange(0, 7)] public int? LoginPersonaState { get; init; }
}

public sealed record SteamLoginEventDto
{
    [IpcStringValues(
        "connecting", "authenticating", "guardCodeNeeded", "deviceConfirmationNeeded", "qrCode",
        "success", "error", "cancelled", "userDisconnected", "userReconnected", "reconnectFailed")]
    public required string Type { get; init; }
    [IpcOptional] public SteamLoginEventDataDto? Data { get; init; }
}

public sealed record SteamLoginEventDataDto
{
    [IpcOptional, IpcStringValues("device", "email")] public string? GuardType { get; init; }
    [IpcOptional] public string? Email { get; init; }
    [IpcOptional] public bool? PreviousCodeWasIncorrect { get; init; }
    [IpcOptional] public string? QrImageBase64 { get; init; }
    [IpcOptional] public string? AccountName { get; init; }
    [IpcOptional] public string? Message { get; init; }
    [IpcOptional] public string? ErrorCode { get; init; }
}

public sealed record SteamOperationalStatusDto
{
    [IpcStringValues("online", "degraded", "offline")] public required string Connectivity { get; init; }
    public required IReadOnlyList<SteamDependencyHealthDto> Dependencies { get; init; }
    public required IReadOnlyList<SteamSessionStatusDto> Sessions { get; init; }
    public required IReadOnlyList<SteamResourceStatusDto> Resources { get; init; }
    public required IReadOnlyList<string> ReauthenticationAccounts { get; init; }
    [IpcNumber] public required long ChangedAt { get; init; }
}

public sealed record SteamDependencyHealthDto
{
    public required string Dependency { get; init; }
    [IpcStringValues("unknown", "healthy", "degraded", "unavailable")] public required string State { get; init; }
    [IpcOptional, IpcNumber] public long? LastSuccessAt { get; init; }
    [IpcOptional, IpcNumber] public long? LastFailureAt { get; init; }
    [IpcOptional] public string? FailureKind { get; init; }
    public required bool IsCircuitOpen { get; init; }
    public required bool IsRateLimited { get; init; }
}

public sealed record SteamSessionStatusDto
{
    public required string AccountName { get; init; }
    [IpcStringValues(
        "disconnected", "connecting", "authenticating", "ready", "reconnectWaiting", "reconnecting",
        "reauthenticationRequired", "failed", "stopping")]
    public required string State { get; init; }
    [IpcNumber] public required long Generation { get; init; }
    public required int ReconnectAttempt { get; init; }
    [IpcOptional] public string? ErrorCode { get; init; }
    [IpcOptional] public int? PersonaState { get; init; }
}

public sealed record SteamResourceStatusDto
{
    public required string ResourceKind { get; init; }
    public required string AccountName { get; init; }
    [IpcOptional, IpcStringValues("memory", "sqlite", "publicData", "cm", "http")] public string? Source { get; init; }
    [IpcOptional, IpcStringValues("fresh", "stale", "expired")] public string? Freshness { get; init; }
    [IpcOptional, IpcNumber] public long? LastSuccessfulUpdate { get; init; }
    [IpcOptional] public string? FailureKind { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
}

public sealed record SteamLocalDataSourcesDto
{
    public required IReadOnlyList<SteamLocalDataSourceDto> Sources { get; init; }
    [IpcNumber] public required long CheckedAt { get; init; }
}

public sealed record SteamLocalDataSourceDto
{
    [IpcStringValues(
        "registry.steam", "registry.activeProcess", "registry.apps",
        "file.loginUsersVdf", "file.libraryFoldersVdf", "file.appManifests",
        "file.configVdf", "file.localConfigVdf", "job.appRunningStatus")]
    public required string Id { get; init; }
    [IpcStringValues("registry", "file", "job")] public required string Kind { get; init; }
    [IpcOptional] public string? Path { get; init; }
    [IpcStringValues("ok", "missing", "parseFailed")] public required string Status { get; init; }
    [IpcOptional] public int? ItemCount { get; init; }
    [IpcOptional] public int? FailedCount { get; init; }
    [IpcOptional] public string? Error { get; init; }
}

public sealed record SteamFriendsTrackingRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcMaxLength(20)] public required IReadOnlyList<string> FriendSteamIds { get; init; }
}

public sealed record FriendObservationWindowsRequest
{
    /// <summary>只要这些账号的；不给就是全部。</summary>
    [IpcOptional] public IReadOnlyList<string>? AccountNames { get; init; }
}

/// <summary>
/// 应用能看到好友状态的时间段（CM 会话在线期间）。好友的在线 / 游戏区间按它裁剪：
/// 应用退出或会话断开时不会补一条「离线」，窗口之外的时间不能算在线。
/// 窗口表加上之前的记录没有窗口，Host 按记录时间推算（每条往后算半小时，重叠的合并）。
/// </summary>
public sealed record FriendObservationWindowsDto
{
    public required IReadOnlyList<FriendObservationWindowDto> Windows { get; init; }
}

public sealed record FriendObservationWindowDto
{
    public required string AccountName { get; init; }
    /// <summary>Unix 秒。</summary>
    [IpcNumber] public required long StartedAt { get; init; }
    [IpcNumber] public required long EndedAt { get; init; }
}

public sealed record FriendStatusRecordsQueryRequest
{
    [IpcOptional, IpcMaxLength(64)] public string? AccountName { get; init; }
    [IpcOptional, IpcMaxLength(20)] public string? FriendSteamId { get; init; }
    [IpcOptional, IpcMaxLength(32)] public string? ChangeType { get; init; }
    [IpcOptional, IpcNumber] public long? StartTime { get; init; }
    [IpcOptional, IpcNumber] public long? EndTime { get; init; }
    [IpcOptional, IpcRange(1, 1000)] public int? Limit { get; init; }
    [IpcOptional, IpcRange(1, int.MaxValue)] public int? BeforeId { get; init; }
}

public sealed record FriendStatusRecordsClearRequest
{
    [IpcOptional, IpcMaxLength(64)] public string? AccountName { get; init; }
    [IpcOptional, IpcMaxLength(20)] public string? FriendSteamId { get; init; }
}

public sealed record FriendStatusRecordDto
{
    public required int Id { get; init; }
    public required string AccountName { get; init; }
    public required string FriendSteamId { get; init; }
    public required string FriendPersonaName { get; init; }
    public required string ChangeType { get; init; }
    [IpcOptional] public string? PreviousValue { get; init; }
    [IpcOptional] public string? CurrentValue { get; init; }
    [IpcNumber] public required long Timestamp { get; init; }
}

public sealed record SteamFriendCompareRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcMaxLength(20)] public required string FriendSteamId { get; init; }
}

public sealed record SteamFriendAchievementsRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcMaxLength(20)] public required string FriendSteamId { get; init; }
    [IpcRange(1, uint.MaxValue)] public required uint AppId { get; init; }
}

public sealed record SteamFriendGameDto
{
    public required int AppId { get; init; }
    public required string Name { get; init; }
    public required int PlaytimeForever { get; init; }
    public required int Playtime2Weeks { get; init; }
    public required int RtimeLastPlayed { get; init; }
    public required bool HasCommunityVisibleStats { get; init; }
    public required int AchievementTotal { get; init; }
    public required int AchievementUnlocked { get; init; }
    public required double AchievementPercentage { get; init; }
}

public sealed record SteamFriendLibraryResultDto
{
    [IpcStringValues("success", "failure")] public required string Status { get; init; }
    public required string FriendSteamId { get; init; }
    public required IReadOnlyList<SteamFriendGameDto> Games { get; init; }
    [IpcOptional, IpcNumber] public long? FetchedAt { get; init; }
    [IpcOptional, IpcStringValues(
        "offline", "authenticationRequired", "forbidden", "notFound", "rateLimited",
        "transient", "timeout", "protocol", "invalidData", "unknown")]
    public string? Failure { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
}

public sealed record SteamFriendAchievementUnlockDto
{
    public required string InternalName { get; init; }
    [IpcOptional] public bool? IsUnlocked { get; init; }
    [IpcOptional, IpcNumber] public long? UnlockTimeUtc { get; init; }
}

public sealed record SteamFriendAchievementsResultDto
{
    [IpcStringValues("success", "failure")] public required string Status { get; init; }
    public required string FriendSteamId { get; init; }
    public required uint AppId { get; init; }
    public required IReadOnlyList<SteamFriendAchievementUnlockDto> Unlocks { get; init; }
    [IpcOptional, IpcStringValues(
        "offline", "authenticationRequired", "forbidden", "notFound", "rateLimited",
        "transient", "timeout", "protocol", "invalidData", "unknown")]
    public string? Failure { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
}

[IpcTypeName("SteamFriendsUpdateEvent")]
public sealed record SteamFriendsUpdatedEventDto(string AccountName, SteamFriendsDataDto Data);

[IpcTypeName("SteamFriendData")]
public sealed record SteamFriendsDataDto(
    string AccountName,
    SteamFriendDto CurrentUser,
    IReadOnlyList<SteamFriendDto> Friends,
    int LastUpdateTime,
    [property: IpcOptional, IpcNumber] long? SyncExpiresAt = null);

[IpcTypeName("SteamFriendInfo")]
public sealed record SteamFriendDto
{
    public required string SteamId { get; init; }
    public required string PersonaName { get; init; }
    public required int PersonaState { get; init; }
    public required int PersonaStateFlags { get; init; }
    public required int Relationship { get; init; }
    public required string GameName { get; init; }
    public required string GameId { get; init; }
    public required string AvatarHash { get; init; }
    [IpcNumber] public required long LastLogOff { get; init; }
    [IpcNumber] public required long LastLogOn { get; init; }
    public required string RichPresence { get; init; }
    [IpcOptional] public int? Level { get; init; }
    public required string Nickname { get; init; }
}

public sealed record SteamOwnedGameDto
{
    public required int AppId { get; init; }
    public required string Name { get; init; }
    public required string NameLocalized { get; init; }
    public required int PlaytimeForever { get; init; }
    public required int Playtime2Weeks { get; init; }
    public required int RtimeLastPlayed { get; init; }
    /// <summary>Steam 记录的首次游玩时间（Unix 秒），0 表示不知道。</summary>
    public required int RtimeFirstPlayed { get; init; }
    public required string ImgIconUrl { get; init; }
    public required bool HasCommunityVisibleStats { get; init; }
    public required IReadOnlyList<int> ContentDescriptorIds { get; init; }
    public required bool IsOwned { get; init; }
    public required bool IsFamilyShared { get; init; }
    public required bool IsInWishlist { get; init; }
    public required IReadOnlyList<string> OwnerSteamIds { get; init; }
    public required IReadOnlyList<string> OwnerNames { get; init; }
    public required int AchievementTotal { get; init; }
    public required int AchievementUnlocked { get; init; }
    public required double AchievementPercentage { get; init; }
}

public sealed record SteamLibraryAccountSummaryDto
{
    public required string AccountName { get; init; }
    public required int GameCount { get; init; }
}

public sealed record SteamLibraryResultDto
{
    [IpcStringValues("success", "partial", "failure")] public required string Status { get; init; }
    public required IReadOnlyList<SteamLibraryAccountSummaryDto> Accounts { get; init; }
    public required IReadOnlyList<SteamResourceStatusDto> Resources { get; init; }
    /// <summary>同步被用户取消，内容是现有快照。</summary>
    public required bool Cancelled { get; init; }
}

public sealed record SteamLibraryPageRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcRange(0, int.MaxValue)] public required int Offset { get; init; }
    [IpcRange(1, 500)] public required int Limit { get; init; }
}

public sealed record SteamLibraryPageDto
{
    public required int Total { get; init; }
    public required IReadOnlyList<SteamOwnedGameDto> Items { get; init; }
    [IpcOptional, IpcNumber] public int? NextOffset { get; init; }
}

public sealed record SteamFriendsResultDto
{
    [IpcStringValues("success", "partial", "failure")] public required string Status { get; init; }
    public required IReadOnlyList<SteamFriendsDataDto> Accounts { get; init; }
    public required IReadOnlyList<SteamResourceStatusDto> Resources { get; init; }
}

public sealed record SteamAchievementOverviewRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
}

public sealed record SteamAchievementGameRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcRange(1, uint.MaxValue)] public required uint AppId { get; init; }
}

public sealed record SteamAchievementOverviewResultDto
{
    [IpcStringValues("success")] public required string Status { get; init; }
    public required string AccountName { get; init; }
    public required IReadOnlyList<SteamAchievementOverviewItemDto> Games { get; init; }
    [IpcOptional, IpcStringValues("memory", "sqlite", "publicData", "cm", "http")]
    public string? Source { get; init; }
    [IpcOptional, IpcStringValues("fresh", "stale", "expired")] public string? Freshness { get; init; }
    [IpcOptional, IpcNumber] public long? LastSuccessfulUpdate { get; init; }
    public required bool Partial { get; init; }
    [IpcOptional, IpcStringValues(
        "offline", "authenticationRequired", "forbidden", "notFound", "rateLimited",
        "transient", "timeout", "protocol", "invalidData", "unknown")]
    public string? Failure { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
}

public sealed record SteamAchievementOverviewItemDto
{
    public required uint AppId { get; init; }
    public required string Name { get; init; }
    public required string LocalizedName { get; init; }
    public required int PlaytimeForever { get; init; }
    [IpcNumber] public required long LastPlayedAt { get; init; }
    [IpcOptional] public SteamAchievementProgressDto? Progress { get; init; }
}

public sealed record SteamAchievementProgressDto
{
    public required uint AppId { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    public required double Percentage { get; init; }
    [IpcOptional, IpcNumber] public int? BaseGameTotal { get; init; }
    [IpcOptional, IpcNumber] public int? GroupsCompletedBase { get; init; }
    [IpcOptional, IpcNumber] public int? GroupsTotalBase { get; init; }
    [IpcOptional, IpcNumber] public int? GroupsCompletedDlc { get; init; }
    [IpcOptional, IpcNumber] public int? GroupsTotalDlc { get; init; }
}

public sealed record SteamAchievementGameResultDto
{
    [IpcStringValues("success", "failure")] public required string Status { get; init; }
    public required uint AppId { get; init; }
    public required string AppName { get; init; }
    public required string Language { get; init; }
    [IpcOptional] public uint? SchemaHash { get; init; }
    public required IReadOnlyList<SteamAchievementDto> Achievements { get; init; }
    public required IReadOnlyList<SteamAchievementGroupDto> Groups { get; init; }
    public required IReadOnlyList<SteamAchievementSetDto> Sets { get; init; }
    /// <summary>DLC 是否按授权精确判断；否则用「解锁过该集任一成就才计入」推断</summary>
    public required bool OwnershipKnown { get; init; }
    public required SteamAchievementSummaryDto Summary { get; init; }
    [IpcOptional, IpcStringValues("memory", "sqlite", "publicData", "cm", "http")]
    public string? Source { get; init; }
    [IpcOptional, IpcStringValues("fresh", "stale", "expired")] public string? Freshness { get; init; }
    [IpcOptional, IpcNumber] public long? LastSuccessfulUpdate { get; init; }
    public required bool Partial { get; init; }
    public required bool Stale { get; init; }
    [IpcOptional, IpcStringValues(
        "offline", "authenticationRequired", "forbidden", "notFound", "rateLimited",
        "transient", "timeout", "protocol", "invalidData", "unknown")]
    public string? Failure { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
    public required SteamAchievementResourceStateDto ProgressState { get; init; }
}

public sealed record SteamAchievementDto
{
    [IpcOptional] public uint? InternalKey { get; init; }
    public required string InternalName { get; init; }
    public required string LocalizedName { get; init; }
    public required string LocalizedDescription { get; init; }
    public required string Icon { get; init; }
    public required string IconGray { get; init; }
    public required bool Hidden { get; init; }
    [IpcOptional] public double? GlobalUnlockedPercent { get; init; }
    [IpcOptional] public uint? GroupId { get; init; }
    public required bool Archived { get; init; }
    public required bool Counted { get; init; }
    [IpcStringValues("none", "int", "float", "unknown")] public required string ProgressType { get; init; }
    [IpcOptional] public double? MinProgress { get; init; }
    [IpcOptional] public double? MaxProgress { get; init; }
    [IpcOptional] public bool? IsUnlocked { get; init; }
    [IpcOptional, IpcNumber] public long? UnlockTimeUtc { get; init; }
    public required bool IsRevealed { get; init; }
}

public sealed record SteamAchievementGroupDto
{
    public required uint GroupId { get; init; }
    public required string LocalizedName { get; init; }
    [IpcOptional] public uint? DlcAppId { get; init; }
    public required bool Archived { get; init; }
    public required bool DeveloperOnly { get; init; }
    public required bool IsPublic { get; init; }
    public required uint Order { get; init; }
    [IpcOptional, IpcNumber] public int? TotalAchievements { get; init; }
    [IpcOptional, IpcNumber] public int? CompletionAchievements { get; init; }
}

public sealed record SteamAchievementSetDto
{
    public required uint GroupId { get; init; }
    public required string LocalizedName { get; init; }
    [IpcOptional] public uint? DlcAppId { get; init; }
    public required bool Archived { get; init; }
    public required bool Counted { get; init; }
    [IpcOptional] public bool? Owned { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    public required int AllTotal { get; init; }
    public required bool Completed { get; init; }
    [IpcOptional, IpcNumber] public long? CompletedAt { get; init; }
}

public sealed record SteamAchievementSummaryDto
{
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    public required int Unknown { get; init; }
    [IpcOptional] public double? Percentage { get; init; }
    public required int AllTotal { get; init; }
    public required int AllUnlocked { get; init; }
}

public sealed record SteamAchievementResourceStateDto
{
    [IpcOptional, IpcStringValues("memory", "sqlite", "publicData", "cm", "http")]
    public string? Source { get; init; }
    [IpcOptional, IpcStringValues("fresh", "stale", "expired")] public string? Freshness { get; init; }
    [IpcOptional, IpcNumber] public long? LastSuccessfulUpdate { get; init; }
    [IpcOptional, IpcStringValues(
        "offline", "authenticationRequired", "forbidden", "notFound", "rateLimited",
        "transient", "timeout", "protocol", "invalidData", "unknown")]
    public string? Failure { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
    public required bool HasValue { get; init; }
}

public sealed record AchievementArchiveQueryRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcOptional, IpcRange(1, int.MaxValue)] public int? BeforeId { get; init; }
    [IpcOptional, IpcRange(1, 1000)] public int? Limit { get; init; }
}

/// <summary>多个账号最近解锁的成就（按解锁时间倒序，同一成就跨账号去重）。</summary>
public sealed record AchievementArchiveRecentRequest
{
    [IpcMaxLength(64)] public required IReadOnlyList<string> AccountNames { get; init; }
    [IpcRange(1, 200)] public required int Limit { get; init; }
}

/// <summary>永久归档的已解锁成就（每次拉取单游戏成就详情时写入，只增不删）。</summary>
public sealed record AchievementArchiveUnlockDto
{
    public required int Id { get; init; }
    public required uint AppId { get; init; }
    public required string InternalName { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Icon { get; init; }
    public required bool Hidden { get; init; }
    [IpcOptional] public double? GlobalPercent { get; init; }
    [IpcNumber] public required long UnlockTime { get; init; }
    [IpcOptional] public uint? GroupId { get; init; }
    public required bool Archived { get; init; }
}

public sealed record AchievementArchivePageDto
{
    public required IReadOnlyList<AchievementArchiveUnlockDto> Items { get; init; }
    [IpcOptional, IpcNumber] public int? NextBeforeId { get; init; }
}

public sealed record AchievementArchiveGameDto
{
    public required uint AppId { get; init; }
    public required string AppName { get; init; }
    public required string SteamId { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    /// <summary>归档时概览给出的总数 / 已解锁数，用于判断是否有更新（与详情口径可能不同）</summary>
    [IpcOptional, IpcNumber] public int? ProgressTotal { get; init; }
    [IpcOptional, IpcNumber] public int? ProgressUnlocked { get; init; }
    /// <summary>全部成就数。为空表示这行还是成就集适配之前的口径，等待重算</summary>
    [IpcOptional, IpcNumber] public int? AllTotal { get; init; }
    [IpcOptional, IpcNumber] public int? AllUnlocked { get; init; }
    [IpcNumber] public required long SyncedAt { get; init; }
}

public sealed record AchievementArchiveSetDto
{
    [IpcNumber] public required int Id { get; init; }
    public required uint AppId { get; init; }
    public required uint GroupId { get; init; }
    public required string Name { get; init; }
    [IpcOptional] public uint? DlcAppId { get; init; }
    public required bool Archived { get; init; }
    public required bool Counted { get; init; }
    [IpcOptional] public bool? Owned { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    public required int AllTotal { get; init; }
    public required bool Completed { get; init; }
    [IpcOptional, IpcNumber] public long? CompletedAt { get; init; }
    [IpcNumber] public required long SyncedAt { get; init; }
}

public sealed record AchievementArchiveSetPageDto
{
    public required IReadOnlyList<AchievementArchiveSetDto> Items { get; init; }
    [IpcOptional, IpcNumber] public int? NextBeforeId { get; init; }
}

/// <summary>多账号总账：成就取并集、时间取最早一次。按 appId 升序分页；给出 AppIds 时只算这些游戏。</summary>
public sealed record AchievementLedgerRequest
{
    [IpcMaxLength(64)] public required IReadOnlyList<string> AccountNames { get; init; }
    [IpcOptional] public IReadOnlyList<uint>? AppIds { get; init; }
    [IpcOptional, IpcRange(0, int.MaxValue)] public int? Offset { get; init; }
    [IpcOptional, IpcRange(1, 1000)] public int? Limit { get; init; }
}

public sealed record AchievementLedgerSetDto
{
    public required uint GroupId { get; init; }
    public required string Name { get; init; }
    [IpcOptional] public uint? DlcAppId { get; init; }
    public required bool Archived { get; init; }
    public required bool Counted { get; init; }
    [IpcOptional] public bool? Owned { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    public required int AllTotal { get; init; }
    public required bool Completed { get; init; }
    [IpcOptional, IpcNumber] public long? CompletedAt { get; init; }
    /// <summary>合并后才完成：没有任何一个账号在 Steam 上完成这个集。</summary>
    public required bool Synthetic { get; init; }
}

public sealed record AchievementLedgerAccountDto
{
    public required string AccountName { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    public required bool Completed { get; init; }
}

public sealed record AchievementLedgerGameDto
{
    public required uint AppId { get; init; }
    public required string AppName { get; init; }
    public required int Total { get; init; }
    public required int Unlocked { get; init; }
    /// <summary>为空表示参与合并的账号都还是成就集适配之前的口径。</summary>
    [IpcOptional, IpcNumber] public int? AllTotal { get; init; }
    [IpcOptional, IpcNumber] public int? AllUnlocked { get; init; }
    public required bool Completed { get; init; }
    /// <summary>合并后才完成：这份全成就在 Steam 上不存在。</summary>
    public required bool Synthetic { get; init; }
    [IpcOptional, IpcNumber] public long? CompletedAt { get; init; }
    public required IReadOnlyList<AchievementLedgerAccountDto> Accounts { get; init; }
    public required IReadOnlyList<AchievementLedgerSetDto> Sets { get; init; }
}

public sealed record AchievementLedgerPageDto
{
    public required IReadOnlyList<AchievementLedgerGameDto> Items { get; init; }
    [IpcOptional, IpcNumber] public int? NextOffset { get; init; }
}

public sealed record AchievementSchemaChangeDto
{
    [IpcNumber] public required int Id { get; init; }
    public required uint AppId { get; init; }
    public required string InternalName { get; init; }
    public required string Name { get; init; }
    [IpcStringValues("added", "removed", "archived", "restored", "moved", "renamed")]
    public required string Kind { get; init; }
    [IpcOptional] public string? OldValue { get; init; }
    [IpcOptional] public string? NewValue { get; init; }
    [IpcNumber] public required long DetectedAt { get; init; }
}

public sealed record AchievementSchemaChangePageDto
{
    public required IReadOnlyList<AchievementSchemaChangeDto> Items { get; init; }
    [IpcOptional, IpcNumber] public int? NextBeforeId { get; init; }
}

public sealed record AchievementArchiveSyncRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcOptional] public bool? Force { get; init; }
}

public sealed record AchievementArchiveSyncStatusDto
{
    [IpcStringValues("idle", "running", "completed", "cancelled", "failed")] public required string State { get; init; }
    [IpcOptional] public string? AccountName { get; init; }
    public required int Total { get; init; }
    public required int Done { get; init; }
    public required int Failed { get; init; }
    public required int Added { get; init; }
    [IpcOptional] public uint? CurrentAppId { get; init; }
    [IpcOptional] public string? CurrentAppName { get; init; }
    [IpcOptional, IpcNumber] public long? StartedAt { get; init; }
    [IpcOptional, IpcNumber] public long? FinishedAt { get; init; }
    [IpcOptional] public string? Error { get; init; }
}

public sealed record AchievementTargetDto
{
    public required int Id { get; init; }
    public required uint AppId { get; init; }
    public required string AppName { get; init; }
    public required string InternalName { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Icon { get; init; }
    [IpcOptional] public string? Note { get; init; }
    [IpcNumber] public required long CreatedAt { get; init; }
}

public sealed record AchievementTargetAddRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcRange(1, uint.MaxValue)] public required uint AppId { get; init; }
    [IpcMaxLength(256)] public required string AppName { get; init; }
    [IpcMaxLength(256)] public required string InternalName { get; init; }
    [IpcMaxLength(512)] public required string Name { get; init; }
    [IpcMaxLength(2048)] public required string Description { get; init; }
    [IpcMaxLength(1024)] public required string Icon { get; init; }
    [IpcOptional, IpcMaxLength(1024)] public string? Note { get; init; }
}

public sealed record AchievementTargetRemoveRequest
{
    [IpcRange(1, int.MaxValue)] public required int Id { get; init; }
}

public sealed record LibraryAcquisitionPageRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcRange(0, int.MaxValue)] public required int Offset { get; init; }
    [IpcRange(1, 5000)] public required int Limit { get; init; }
}

/// <summary>游戏入库时间：license 来自 Steam 许可证创建时间，observed 为本软件首次在库中观测到的时间。</summary>
public sealed record LibraryAcquisitionDto
{
    public required int AppId { get; init; }
    [IpcNumber] public required long AcquiredAt { get; init; }
    [IpcStringValues("license", "observed")] public required string Source { get; init; }
    [IpcOptional] public uint? PackageId { get; init; }
}

public sealed record LibraryAcquisitionPageDto
{
    public required int Total { get; init; }
    public required IReadOnlyList<LibraryAcquisitionDto> Items { get; init; }
    [IpcOptional, IpcNumber] public int? NextOffset { get; init; }
}

public sealed record LibraryAcquisitionRefreshResultDto
{
    [IpcStringValues("success", "partial", "failure")] public required string Status { get; init; }
    public required int Observed { get; init; }
    public required int Packages { get; init; }
    [IpcOptional, IpcStringValues(
        "offline", "authenticationRequired", "forbidden", "notFound", "rateLimited",
        "transient", "timeout", "protocol", "invalidData", "unknown")]
    public string? Failure { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
}

/// <summary>用户为游戏录入的档案信息：状态、通关日期、评分（1~10）、购买价格与备注。</summary>
public sealed record LibraryGameMetaDto
{
    public required int AppId { get; init; }
    [IpcOptional, IpcStringValues("playing", "completed", "abandoned", "wantToPlay", "shelved", "queued", "endless")]
    public string? Status { get; init; }
    [IpcOptional, IpcNumber] public long? CompletedAt { get; init; }
    [IpcOptional] public int? Rating { get; init; }
    [IpcOptional] public double? Price { get; init; }
    [IpcOptional] public string? Currency { get; init; }
    [IpcOptional] public string? Note { get; init; }
    [IpcNumber] public required long UpdatedAt { get; init; }
}

public sealed record LibraryGameMetaInput
{
    [IpcRange(1, int.MaxValue)] public required int AppId { get; init; }
    [IpcOptional, IpcStringValues("playing", "completed", "abandoned", "wantToPlay", "shelved", "queued", "endless")]
    public string? Status { get; init; }
    [IpcOptional, IpcNumber] public long? CompletedAt { get; init; }
    [IpcOptional, IpcRange(1, 10)] public int? Rating { get; init; }
    [IpcOptional, IpcRange(0, 10_000_000)] public double? Price { get; init; }
    [IpcOptional, IpcMaxLength(8)] public string? Currency { get; init; }
    [IpcOptional, IpcMaxLength(2000)] public string? Note { get; init; }
}

/// <summary>Paginated user-authored game metadata.</summary>
public sealed record LibraryGameMetaQueryRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    [IpcOptional, IpcRange(0, int.MaxValue)] public int? Offset { get; init; }
    [IpcOptional, IpcRange(1, 100)] public int? Limit { get; init; }
}

/// <summary>整行覆盖写入；某行所有可选字段均为空时删除该行。</summary>
public sealed record LibraryGameMetaUpdateRequest
{
    [IpcMaxLength(64)] public required string AccountName { get; init; }
    public required IReadOnlyList<LibraryGameMetaInput> Items { get; init; }
}

public sealed record UpdateAppRunningStatusJobStatusDto(
    bool IsRunning,
    [property: IpcNumber] long LastUpdateTime,
    double IntervalTime);

public sealed record AppSettingsDto
{
    public required bool AutoStart { get; init; }
    public required bool SilentStart { get; init; }
    public required bool AutoUpdate { get; init; }
    [IpcStringValues("zh-CN", "en-US")] public required string Language { get; init; }
    [IpcStringValues("exit", "minimize", "ask")] public required string CloseAction { get; init; }
    [IpcStringValues("/dashboard", "/timeline", "/data-source/local", "/user", "/app", "/useRecord")] public required string HomePage { get; init; }
    [IpcStringValues("light", "dark", "system")] public required string ColorScheme { get; init; }
    public required string ThemeColor { get; init; }
    public required double Radius { get; init; }
    public required double ZoomFactor { get; init; }
    [IpcStringValues("none", "mica", "acrylic")] public required string WindowMaterial { get; init; }
    public required bool ExperimentalFeatures { get; init; }
    public required UpdateAppRunningStatusJobSettingsDto UpdateAppRunningStatusJob { get; init; }
    public required SessionTrackingSettingsDto SessionTracking { get; init; }
    public required NetworkSettingsDto Network { get; init; }
    public required ArchiveSettingsDto Archive { get; init; }
    public required AnalyticsSettingsDto Analytics { get; init; }
    public required WeeklySettingsDto Weekly { get; init; }
    public required AccountSettingsDto Accounts { get; init; }
    public required MemoirSettingsDto Memoir { get; init; }
    [IpcStringValues("stable", "beta")] public required string UpdateChannel { get; init; }
    public required DiagnosticsSettingsDto Diagnostics { get; init; }
    public required bool OnboardingCompleted { get; init; }
    public required AssistantSettingsDto Assistant { get; init; }
    public required LocalApiSettingsDto LocalApi { get; init; }
    public required NintendoSettingsDto Nintendo { get; init; }
    /// <summary>渲染层主播模式的副本，给 AI、MCP、本地接口和 OBS 叠加层用。</summary>
    public required bool StreamerMode { get; init; }
}

public sealed record AssistantSettingsDto
{
    public required bool Enabled { get; init; }
    [IpcStringValues("anthropic", "openai", "ollama")] public required string Provider { get; init; }
    public required string Model { get; init; }
    /// <summary>空字符串表示服务商的默认地址。</summary>
    public required string BaseUrl { get; init; }
    [IpcStringValues("aggregate", "games", "notes", "friends")] public required IReadOnlyList<string> Scopes { get; init; }
    public required bool WeeklyEditorial { get; init; }
}

public sealed record AssistantSettingsPatchDto
{
    [IpcOptional] public bool? Enabled { get; init; }
    [IpcOptional, IpcStringValues("anthropic", "openai", "ollama")] public string? Provider { get; init; }
    [IpcOptional, IpcMaxLength(200)] public string? Model { get; init; }
    /// <summary>只接受 http / https 地址，非法地址整笔更新被拒绝。</summary>
    [IpcOptional, IpcMaxLength(300)] public string? BaseUrl { get; init; }
    [IpcOptional, IpcStringValues("aggregate", "games", "notes", "friends")] public IReadOnlyList<string>? Scopes { get; init; }
    [IpcOptional] public bool? WeeklyEditorial { get; init; }
}

public sealed record LocalApiSettingsDto
{
    public required bool Enabled { get; init; }
    public required int Port { get; init; }
    [IpcStringValues("aggregate", "games", "notes", "friends")] public required IReadOnlyList<string> Scopes { get; init; }
    public required bool McpEnabled { get; init; }
    public required bool MetricsEnabled { get; init; }
    public required bool OverlayEnabled { get; init; }
}

public sealed record LocalApiSettingsPatchDto
{
    [IpcOptional] public bool? Enabled { get; init; }
    [IpcOptional, IpcRange(1024, 65535)] public int? Port { get; init; }
    [IpcOptional, IpcStringValues("aggregate", "games", "notes", "friends")] public IReadOnlyList<string>? Scopes { get; init; }
    [IpcOptional] public bool? McpEnabled { get; init; }
    [IpcOptional] public bool? MetricsEnabled { get; init; }
    [IpcOptional] public bool? OverlayEnabled { get; init; }
}

public sealed record ArchiveSettingsDto
{
    public required bool SaveBackupEnabled { get; init; }
    public required int SaveBackupIntervalHours { get; init; }
    public required bool SaveBackupOnSessionEnd { get; init; }
    public required int SaveBackupMaxTargetMb { get; init; }
    public required int SaveBackupKeepVersions { get; init; }
    public required bool ScreenshotIndexEnabled { get; init; }
    public required int StartupSnapshotKeep { get; init; }
    public required bool AnnualSealEnabled { get; init; }
    public required bool WebCaptureEnabled { get; init; }
    public required bool StoreCoversEnabled { get; init; }
    /// <summary>两位国家代码，空字符串表示自动。</summary>
    public required string StoreRegion { get; init; }
}

public sealed record AnalyticsSettingsDto
{
    public required int DayBoundaryHour { get; init; }
    public required int WeekStart { get; init; }
    public required IReadOnlyList<int> HiddenAppIds { get; init; }
    public required bool RendererMigrated { get; init; }
    public required int PauseDays { get; init; }
    public required int AbandonDays { get; init; }
}

public sealed record AnalyticsSettingsPatchDto
{
    [IpcOptional, IpcRange(0, 6)] public int? DayBoundaryHour { get; init; }
    [IpcOptional, IpcRange(0, 1)] public int? WeekStart { get; init; }
    [IpcOptional] public IReadOnlyList<int>? HiddenAppIds { get; init; }
    [IpcOptional] public bool? RendererMigrated { get; init; }
    [IpcOptional, IpcRange(1, 3650)] public int? PauseDays { get; init; }
    [IpcOptional, IpcRange(2, 3650)] public int? AbandonDays { get; init; }
}

public sealed record WeeklySettingsDto
{
    public required bool Enabled { get; init; }
    [IpcStringValues("open", "notify", "off")] public required string Delivery { get; init; }
    public required bool ExtraEnabled { get; init; }
    public required IReadOnlyList<string> SteamIds { get; init; }
}

/// <summary>「我」：属于用户本人的账号。没确认时 Host 不使用 Mine，渲染层按登录过的账号给出建议。</summary>
public sealed record AccountSettingsDto
{
    public required IReadOnlyList<string> Mine { get; init; }
    public required bool Confirmed { get; init; }
}

public sealed record AccountSettingsPatchDto
{
    [IpcOptional, IpcMaxLength(20)] public IReadOnlyList<string>? Mine { get; init; }
    [IpcOptional] public bool? Confirmed { get; init; }
}

public sealed record MemoirSettingsDto
{
    public required bool PreviouslyOnEnabled { get; init; }
    public required int PreviouslyOnDays { get; init; }
    public required bool YearInReviewEnabled { get; init; }
}

public sealed record MemoirSettingsPatchDto
{
    [IpcOptional] public bool? PreviouslyOnEnabled { get; init; }
    [IpcOptional, IpcRange(7, 3650)] public int? PreviouslyOnDays { get; init; }
    [IpcOptional] public bool? YearInReviewEnabled { get; init; }
}

public sealed record WeeklySettingsPatchDto
{
    [IpcOptional] public bool? Enabled { get; init; }
    [IpcOptional, IpcStringValues("open", "notify", "off")] public string? Delivery { get; init; }
    [IpcOptional] public bool? ExtraEnabled { get; init; }
    [IpcOptional] public IReadOnlyList<string>? SteamIds { get; init; }
}

public sealed record ArchiveSettingsPatchDto
{
    [IpcOptional] public bool? SaveBackupEnabled { get; init; }
    [IpcOptional, IpcRange(1, 168)] public int? SaveBackupIntervalHours { get; init; }
    [IpcOptional] public bool? SaveBackupOnSessionEnd { get; init; }
    [IpcOptional, IpcRange(1, 102400)] public int? SaveBackupMaxTargetMb { get; init; }
    [IpcOptional, IpcRange(0, 1000)] public int? SaveBackupKeepVersions { get; init; }
    [IpcOptional] public bool? ScreenshotIndexEnabled { get; init; }
    [IpcOptional, IpcRange(1, 30)] public int? StartupSnapshotKeep { get; init; }
    [IpcOptional] public bool? AnnualSealEnabled { get; init; }
    [IpcOptional] public bool? WebCaptureEnabled { get; init; }
    [IpcOptional] public bool? StoreCoversEnabled { get; init; }
    [IpcOptional, IpcMaxLength(2)] public string? StoreRegion { get; init; }
}

public sealed record NetworkSettingsDto
{
    [IpcStringValues("system", "none", "custom")] public required string ProxyMode { get; init; }
    public required string ProxyUrl { get; init; }
    public required bool CnOptimized { get; init; }
}

public sealed record UpdateAppRunningStatusJobSettingsDto(bool Enabled, int IntervalSeconds);

public sealed record SessionTrackingSettingsDto(
    bool AfkEnabled,
    int AfkThresholdMinutes,
    int MinDurationSeconds,
    int MergeGapSeconds,
    IReadOnlyList<int> ExcludedAppIds);

public sealed record AppSettingsPatchDto
{
    [IpcOptional] public bool? AutoStart { get; init; }
    [IpcOptional] public bool? SilentStart { get; init; }
    [IpcOptional] public bool? AutoUpdate { get; init; }
    [IpcOptional, IpcStringValues("zh-CN", "en-US")] public string? Language { get; init; }
    [IpcOptional, IpcStringValues("exit", "minimize", "ask")] public string? CloseAction { get; init; }
    [IpcOptional, IpcStringValues("/dashboard", "/timeline", "/data-source/local", "/user", "/app", "/useRecord")] public string? HomePage { get; init; }
    [IpcOptional, IpcStringValues("light", "dark", "system")] public string? ColorScheme { get; init; }
    [IpcOptional, IpcMaxLength(64)] public string? ThemeColor { get; init; }
    [IpcOptional, IpcRange(0, 1)] public double? Radius { get; init; }
    [IpcOptional, IpcRange(0.5, 2.5)] public double? ZoomFactor { get; init; }
    [IpcOptional, IpcStringValues("none", "mica", "acrylic")] public string? WindowMaterial { get; init; }
    [IpcOptional] public bool? ExperimentalFeatures { get; init; }
    [IpcOptional] public UpdateAppRunningStatusJobSettingsPatchDto? UpdateAppRunningStatusJob { get; init; }
    [IpcOptional] public SessionTrackingSettingsPatchDto? SessionTracking { get; init; }
    [IpcOptional] public NetworkSettingsPatchDto? Network { get; init; }
    [IpcOptional] public ArchiveSettingsPatchDto? Archive { get; init; }
    [IpcOptional] public AnalyticsSettingsPatchDto? Analytics { get; init; }
    [IpcOptional] public WeeklySettingsPatchDto? Weekly { get; init; }
    [IpcOptional] public AccountSettingsPatchDto? Accounts { get; init; }
    [IpcOptional] public MemoirSettingsPatchDto? Memoir { get; init; }
    [IpcOptional, IpcStringValues("stable", "beta")] public string? UpdateChannel { get; init; }
    [IpcOptional] public DiagnosticsSettingsPatchDto? Diagnostics { get; init; }
    [IpcOptional] public bool? OnboardingCompleted { get; init; }
    [IpcOptional] public AssistantSettingsPatchDto? Assistant { get; init; }
    [IpcOptional] public LocalApiSettingsPatchDto? LocalApi { get; init; }
    [IpcOptional] public NintendoSettingsPatchDto? Nintendo { get; init; }
    [IpcOptional] public bool? StreamerMode { get; init; }
}

/// <summary>proxyUrl 只接受 scheme://host:port（http / socks5 / socks4），非法地址整笔更新被拒绝。</summary>
public sealed record NetworkSettingsPatchDto
{
    [IpcOptional, IpcStringValues("system", "none", "custom")] public string? ProxyMode { get; init; }
    [IpcOptional, IpcMaxLength(256)] public string? ProxyUrl { get; init; }
    [IpcOptional] public bool? CnOptimized { get; init; }
}

public sealed record NetworkDiagnosticsDto
{
    [IpcNumber] public required long RanAt { get; init; }
    [IpcStringValues("system", "none", "custom")] public required string ProxyMode { get; init; }
    [IpcOptional] public string? ProxyUrl { get; init; }
    /// <summary>访问 Steam 商店实际使用的代理（scheme://host:port）；直连为空。</summary>
    [IpcOptional] public string? EffectiveProxy { get; init; }
    [IpcOptional, IpcStringValues("platform", "environment", "environmentNative", "gsettings", "gsettingsNone", "gsettingsAuto", "gsettingsInvalid", "gsettingsUnavailable")]
    public string? SystemProxySource { get; init; }
    [IpcOptional] public IReadOnlyList<ChromiumProxyRouteDto>? ChromiumRoutes { get; init; }
    public required bool CnOptimized { get; init; }
    /// <summary>当前进程是否已按国内优化放宽超时（启动时固化，切换模式后需重启）。</summary>
    public required bool CnTimeoutsActive { get; init; }
    [IpcStringValues("tcp", "webSocket")] public required string CmTransport { get; init; }
    public required IReadOnlyList<NetworkProbeDto> Probes { get; init; }
    public required IReadOnlyList<NetworkFailureDto> RecentFailures { get; init; }
}

public sealed record ChromiumProxyRouteDto
{
    [IpcStringValues("renderer", "nintendo", "updater")] public required string Session { get; init; }
    public required string Url { get; init; }
    [IpcOptional] public string? Route { get; init; }
}

public sealed record NetworkProbeDto
{
    public required string Id { get; init; }
    [IpcStringValues("steam", "cm", "cdn", "app", "nintendo")] public required string Category { get; init; }
    public required string Target { get; init; }
    [IpcStringValues("ok", "failed", "skipped")] public required string Status { get; init; }
    [IpcOptional] public int? LatencyMs { get; init; }
    [IpcOptional] public int? HttpStatus { get; init; }
    [IpcOptional] public string? ErrorCode { get; init; }
    [IpcOptional] public string? ErrorMessage { get; init; }
    public required bool ViaProxy { get; init; }
}

public sealed record NetworkFailureDto
{
    public required string Dependency { get; init; }
    public required string FailureKind { get; init; }
    [IpcOptional] public string? DiagnosticCode { get; init; }
    public required bool IsCircuitOpen { get; init; }
    public required bool IsRateLimited { get; init; }
    [IpcNumber] public required long At { get; init; }
}

public sealed record UpdateAppRunningStatusJobSettingsPatchDto
{
    [IpcOptional] public bool? Enabled { get; init; }
    [IpcOptional, IpcRange(1, 86400)] public int? IntervalSeconds { get; init; }
}

public sealed record SessionTrackingSettingsPatchDto
{
    [IpcOptional] public bool? AfkEnabled { get; init; }
    [IpcOptional, IpcRange(1, 120)] public int? AfkThresholdMinutes { get; init; }
    [IpcOptional, IpcRange(0, 3600)] public int? MinDurationSeconds { get; init; }
    [IpcOptional, IpcRange(0, 3600)] public int? MergeGapSeconds { get; init; }
    [IpcOptional, IpcRange(1, int.MaxValue)] public IReadOnlyList<int>? ExcludedAppIds { get; init; }
}

public sealed record UpdaterStatusDto
{
    public required bool AutoUpdateEnabled { get; init; }
    public required bool IsChecking { get; init; }
    public required bool IsDownloading { get; init; }
    public required int CheckUpdateInterval { get; init; }
    public required string CurrentVersion { get; init; }
    [IpcStringValues("stable", "beta")] public required string Channel { get; init; }
    /// <summary>auto：应用内下载并安装；notify：只提示新版本，下载跳转发布页；managed：由包管理器更新。</summary>
    [IpcStringValues("auto", "notify", "managed")] public required string UpdateMode { get; init; }
    public required string Distribution { get; init; }
    [IpcOptional] public string? ManagedUpdateCommand { get; init; }
    /// <summary>检测到的新版本发布页（notify / managed 模式下「下载」打开此页）。</summary>
    [IpcOptional] public string? ReleasePageUrl { get; init; }
}

public sealed record UpdaterEventDto
{
    [IpcStringValues(
        "checking-for-update", "update-available", "update-not-available", "download-progress",
        "update-downloaded", "error")]
    public required string UpdaterEvent { get; init; }
    [IpcOptional] public UpdaterEventPayload? Data { get; init; }
}

[IpcUnion(typeof(string), typeof(UpdaterEventDataDto))]
[JsonConverter(typeof(UpdaterEventPayloadJsonConverter))]
public abstract record UpdaterEventPayload;

public sealed record UpdaterVersionEventPayload(string Value) : UpdaterEventPayload;

public sealed record UpdaterDetailsEventPayload(UpdaterEventDataDto Value) : UpdaterEventPayload;

public sealed class UpdaterEventPayloadJsonConverter : JsonConverter<UpdaterEventPayload>
{
    public override UpdaterEventPayload Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => throw new NotSupportedException("Updater event payloads are output-only.");

    public override void Write(Utf8JsonWriter writer, UpdaterEventPayload value, JsonSerializerOptions options)
    {
        switch (value)
        {
            case UpdaterVersionEventPayload version:
                writer.WriteStringValue(version.Value);
                break;
            case UpdaterDetailsEventPayload details:
                JsonSerializer.Serialize(writer, details.Value, options);
                break;
            default:
                throw new JsonException($"Unsupported updater event payload: {value.GetType().Name}");
        }
    }
}

public sealed record UpdaterEventDataDto
{
    [IpcOptional] public string? Version { get; init; }
    [IpcOptional] public IReadOnlyList<UpdaterFileDto>? Files { get; init; }
    [IpcOptional] public string? ReleaseDate { get; init; }
    [IpcOptional] public string? ReleaseName { get; init; }
    [IpcOptional] public IReadOnlyList<UpdaterReleaseNoteDto>? ReleaseNotes { get; init; }
    [IpcOptional] public double? StagingPercentage { get; init; }
    [IpcOptional] public string? Progress { get; init; }
    [IpcOptional, IpcNumber] public long? BytesPerSecond { get; init; }
    [IpcOptional] public double? Percent { get; init; }
    [IpcOptional, IpcNumber] public long? Transferred { get; init; }
    [IpcOptional, IpcNumber] public long? Total { get; init; }
    [IpcOptional] public string? Message { get; init; }
}

public sealed record UpdaterFileDto
{
    public required string Url { get; init; }
    public required double Size { get; init; }
    public required double BlockMapSize { get; init; }
    public required string Sha512 { get; init; }
    public required bool IsAdminRightsRequired { get; init; }
}

public sealed record UpdaterReleaseNoteDto(string Version, string Note);

public sealed record SessionListQueryRequest
{
    [IpcOptional] public IReadOnlyList<string>? SteamIds { get; init; }
    [IpcOptional] public IReadOnlyList<int>? AppIds { get; init; }
    [IpcOptional] public int? StartDate { get; init; }
    [IpcOptional] public int? EndDate { get; init; }
    [IpcOptional, IpcMaxLength(100)] public string? Keyword { get; init; }
    [IpcOptional, IpcMaxLength(32)] public string? Tag { get; init; }
    /// <summary>只看带这些自动标签的会话（位标记，任一命中）。</summary>
    [IpcOptional, IpcRange(1, 31)] public int? AutoTags { get; init; }
    [IpcOptional, IpcStringValues("all", "completed", "ongoing", "discarded")] public string? Status { get; init; }
    [IpcOptional, IpcStringValues("startTime", "duration", "idleDuration")] public string? SortField { get; init; }
    [IpcOptional, IpcStringValues("asc", "desc")] public string? SortOrder { get; init; }
    [IpcRange(1, 100000)] public required int Page { get; init; }
    [IpcRange(1, 200)] public required int PageSize { get; init; }
}

public sealed record SessionRecordDto
{
    public required int Id { get; init; }
    public required int AppId { get; init; }
    public required string SteamId { get; init; }
    public required int StartTime { get; init; }
    [IpcOptional] public int? EndTime { get; init; }
    [IpcOptional] public int? Duration { get; init; }
    [IpcNumber] public required long IdleDuration { get; init; }
    [IpcOptional, IpcNumber] public long? ForegroundDuration { get; init; }
    [IpcOptional] public string? DeviceId { get; init; }
    [IpcOptional] public string? DeviceName { get; init; }
    [IpcStringValues("auto", "merged", "imported")] public required string Source { get; init; }
    [IpcStringValues("completed", "ongoing", "discarded")] public required string Status { get; init; }
    [IpcOptional, IpcStringValues("exited", "suspended", "recovered", "ended", "discarded")] public string? EndReason { get; init; }
    [IpcOptional] public string? Note { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    /// <summary>会话自动标签（位标记）。</summary>
    public required int AutoTags { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    [IpcOptional] public string? AppNameLocalized { get; init; }
    [IpcOptional] public string? UserPersonaName { get; init; }
    [IpcOptional] public int? UpdatedAt { get; init; }
}

public sealed record SessionListDto(IReadOnlyList<SessionRecordDto> Items, int Total);

public sealed record SessionUpdateRequest
{
    [IpcRange(1, int.MaxValue)] public required int Id { get; init; }
    public required int StartTime { get; init; }
    public required int EndTime { get; init; }
    [IpcOptional, IpcMaxLength(2000)] public string? Note { get; init; }
    [IpcOptional, IpcMaxLength(32)] public IReadOnlyList<string>? Tags { get; init; }
}

public sealed record SessionIdsRequest
{
    [IpcRange(1, int.MaxValue)] public required IReadOnlyList<int> Ids { get; init; }
}

public sealed record SessionMutationResultDto
{
    public required bool Success { get; init; }
    [IpcOptional, IpcStringValues("notFound", "ongoing", "invalidRange", "tooFew", "discarded", "mismatch")]
    public string? Error { get; init; }
}

public sealed record SessionAppDto
{
    public required int AppId { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    [IpcOptional] public string? AppNameLocalized { get; init; }
    public required int SessionCount { get; init; }
}

public sealed record PlaytimeHistoryQueryRequest
{
    [IpcOptional] public IReadOnlyList<string>? SteamIds { get; init; }
    [IpcOptional, IpcRange(1, int.MaxValue)] public IReadOnlyList<int>? AppIds { get; init; }
}

public sealed record PlaytimeHistoryOverviewDto
{
    public required IReadOnlyList<PlaytimeReconciliationDto> Games { get; init; }
    public required IReadOnlyList<PlaytimeDiscrepancyDto> Discrepancies { get; init; }
    public required int SnapshotCount { get; init; }
    [IpcOptional] public int? FirstCapturedAt { get; init; }
    [IpcOptional] public int? LastCapturedAt { get; init; }
}

public sealed record PlaytimeReconciliationDto
{
    public required string SteamId { get; init; }
    public required int AppId { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    [IpcOptional] public string? UserPersonaName { get; init; }
    public required int OfficialMinutes { get; init; }
    public required int BaselineSeconds { get; init; }
    public required int BaselineAt { get; init; }
    public required int LastObservedAt { get; init; }
    [IpcOptional] public int? LastPlayedAt { get; init; }
    public required int OfficialDeltaSeconds { get; init; }
    public required int LocalTrackedSeconds { get; init; }
    public required int LocalTotalSeconds { get; init; }
    public required int UntrackedSeconds { get; init; }
    [IpcStringValues("matched", "untracked", "overcounted")] public required string Status { get; init; }
    public required int SnapshotCount { get; init; }
    [IpcStringValues("localconfig", "cm")] public required string Source { get; init; }
}

public sealed record PlaytimeDiscrepancyDto
{
    public required string SteamId { get; init; }
    public required int AppId { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    public required int From { get; init; }
    public required int To { get; init; }
    public required int OfficialSeconds { get; init; }
    public required int LocalSeconds { get; init; }
}

public sealed record PlaytimeCaptureResultDto
{
    public required bool Success { get; init; }
    public required int Observed { get; init; }
    public required int Inserted { get; init; }
    public required int Updated { get; init; }
    public required IReadOnlyList<string> Sources { get; init; }
    [IpcOptional, IpcStringValues("noSource", "failed")] public string? Error { get; init; }
}

public sealed record SessionImportRequest
{
    [IpcMaxLength(260)] public required string FileName { get; init; }
    [IpcMaxLength(6_000_000)] public required string Content { get; init; }
    [IpcOptional, IpcMaxLength(20)] public string? DefaultSteamId { get; init; }
    [IpcOptional] public bool? SkipDuplicates { get; init; }
    [IpcOptional] public bool? SkipOverlaps { get; init; }
}

public sealed record SessionImportPreviewDto
{
    [IpcOptional, IpcStringValues("empty", "noHeader", "missingAppId", "missingStart", "missingEndOrDuration", "tooManyRows")]
    public string? FatalError { get; init; }
    public required IReadOnlyList<string> Columns { get; init; }
    public required IReadOnlyList<SessionImportColumnMappingDto> Mapping { get; init; }
    public required int TotalRows { get; init; }
    public required int ValidRows { get; init; }
    public required int NewRows { get; init; }
    public required int DuplicateRows { get; init; }
    public required int OverlapRows { get; init; }
    public required int ErrorRows { get; init; }
    public required int AppCount { get; init; }
    public required int NewSeconds { get; init; }
    [IpcOptional] public int? MinStartTime { get; init; }
    [IpcOptional] public int? MaxEndTime { get; init; }
    public required IReadOnlyList<SessionImportRowErrorDto> Errors { get; init; }
    public required IReadOnlyList<SessionImportRowDto> Sample { get; init; }
}

public sealed record SessionImportColumnMappingDto(
    [property: IpcStringValues("appId", "appName", "steamId", "start", "end", "durationSeconds", "durationMinutes", "durationHours", "note", "tags")]
    string Field,
    string Column);

public sealed record SessionImportRowErrorDto
{
    public required int Line { get; init; }
    [IpcStringValues(
        "invalidAppId", "invalidStart", "invalidEnd", "invalidDuration", "invalidRange",
        "invalidSteamId", "missingSteamId", "futureTime")]
    public required string Code { get; init; }
    [IpcOptional] public string? Value { get; init; }
}

public sealed record SessionImportRowDto
{
    public required int Line { get; init; }
    public required int AppId { get; init; }
    [IpcOptional] public string? AppName { get; init; }
    public required string SteamId { get; init; }
    public required int StartTime { get; init; }
    public required int EndTime { get; init; }
    public required int Duration { get; init; }
    [IpcOptional] public string? Note { get; init; }
    [IpcStringValues("new", "duplicate", "overlap")] public required string Status { get; init; }
}

public sealed record SessionImportCommitResultDto
{
    public required bool Success { get; init; }
    [IpcOptional] public int? BatchId { get; init; }
    public required int Inserted { get; init; }
    public required int Skipped { get; init; }
    [IpcOptional, IpcStringValues("invalidFile", "nothingToImport", "failed")] public string? Error { get; init; }
}

public sealed record SessionImportBatchDto
{
    public required int Id { get; init; }
    public required string FileName { get; init; }
    public required int CreatedAt { get; init; }
    public required int RowCount { get; init; }
    public required int RemainingCount { get; init; }
    [IpcOptional] public string? DeviceName { get; init; }
}

public sealed record SessionImportBatchDeleteRequest
{
    [IpcRange(1, int.MaxValue)] public required int Id { get; init; }
}

public sealed record StatsDatasetRequest
{
    [IpcOptional] public IReadOnlyList<string>? SteamIds { get; init; }
    [IpcRange(0, int.MaxValue)] public required int Offset { get; init; }
    [IpcRange(1, 10000)] public required int Limit { get; init; }
}

/// <summary>
/// 统计数据集（分页，避免单条 IPC 消息过大）。Sessions 扁平化，每 6 个数字一条：
/// appId, userIndex（Users 下标）, startTime, duration, idleDuration, autoTags。
/// Users/Apps/Baselines 仅在 Offset = 0 时返回完整列表。
/// </summary>
public sealed record StatsDatasetDto
{
    public required IReadOnlyList<StatsUserDto> Users { get; init; }
    public required IReadOnlyList<StatsAppDto> Apps { get; init; }
    public required IReadOnlyList<StatsBaselineDto> Baselines { get; init; }
    public required IReadOnlyList<int> Sessions { get; init; }
    public required int Total { get; init; }
    [IpcOptional] public int? NextOffset { get; init; }
    [IpcNumber] public required long LastUpdateTime { get; init; }
}

/// <summary>
/// 统计数据集的修订号：已结束的会话、清洗规则或历史基线有变化时才变。
/// 渲染层定时刷新前先比它，没变就不用把整份数据集（十年档案是七页）再拉一遍。
/// 应用名、类型这类元数据的变化不在里面，渲染层仍会低频整份重载。
/// </summary>
public sealed record StatsDatasetRevisionDto
{
    public required string Revision { get; init; }
}

public sealed record StatsUserDto
{
    public required string SteamId { get; init; }
    [IpcOptional] public string? PersonaName { get; init; }
    [IpcOptional] public string? AccountName { get; init; }
}

public sealed record StatsAppDto
{
    public required int AppId { get; init; }
    [IpcOptional] public string? Name { get; init; }
    [IpcOptional] public string? Type { get; init; }
    [IpcOptional] public string? Developer { get; init; }
    [IpcOptional] public string? Publisher { get; init; }
    public required bool Installed { get; init; }
    /// <summary>类型（公共数据层，按界面语言，「; 」分隔）。</summary>
    [IpcOptional] public string? Genres { get; init; }
    /// <summary>标签（公共数据层，「; 」分隔）。</summary>
    [IpcOptional] public string? Tags { get; init; }
    /// <summary>系列名（商店）。</summary>
    [IpcOptional] public string? Franchise { get; init; }
    /// <summary>好评率（0~100）。</summary>
    [IpcOptional] public int? ReviewPercent { get; init; }
    [IpcOptional] public int? ReviewCount { get; init; }
    /// <summary>拥有者数量的下限（公共数据层，来自 SteamSpy）。</summary>
    [IpcOptional, IpcNumber] public long? Owners { get; init; }
}

public sealed record StatsBaselineDto
{
    public required string SteamId { get; init; }
    public required int AppId { get; init; }
    public required int BaselineSeconds { get; init; }
    public required int BaselineAt { get; init; }
    public required int OfficialMinutes { get; init; }
    public required int UntrackedSeconds { get; init; }
}

public sealed record SteamAppActionRequest
{
    [IpcRange(1, int.MaxValue)] public required int AppId { get; init; }
    [IpcStringValues("run", "validate", "store", "details")] public required string Action { get; init; }
}

public sealed record TrayStateRequest
{
    [IpcMaxLength(127)] public required string ToolTip { get; init; }
    [IpcMaxLength(120)] public required IReadOnlyList<string> StatusLines { get; init; }
    public required IReadOnlyList<TrayAccountItem> Accounts { get; init; }
    public required IReadOnlyList<TrayPageItem> Pages { get; init; }
    public required TrayLabels Labels { get; init; }
}

public sealed record TrayAccountItem
{
    [IpcMaxLength(32)] public required string SteamId { get; init; }
    [IpcMaxLength(128)] public required string Label { get; init; }
    public required bool Current { get; init; }
}

public sealed record TrayPageItem
{
    [IpcMaxLength(128)] public required string Path { get; init; }
    [IpcMaxLength(64)] public required string Label { get; init; }
}

public sealed record TrayLabels
{
    [IpcMaxLength(64)] public required string ShowWindow { get; init; }
    [IpcMaxLength(64)] public required string SwitchAccount { get; init; }
    [IpcMaxLength(64)] public required string OpenPage { get; init; }
    [IpcMaxLength(64)] public required string Exit { get; init; }
}

public sealed record TrayCommandDto
{
    [IpcStringValues("navigate", "accountSwitched", "close", "exit")] public required string Type { get; init; }
    [IpcOptional] public string? Path { get; init; }
    [IpcOptional] public bool? Success { get; init; }
    [IpcOptional] public string? Label { get; init; }
}

public sealed record NotificationShowRequest
{
    [IpcMaxLength(128)] public required string Title { get; init; }
    [IpcMaxLength(512)] public required string Body { get; init; }
    [IpcOptional, IpcMaxLength(128)] public string? Path { get; init; }
}
