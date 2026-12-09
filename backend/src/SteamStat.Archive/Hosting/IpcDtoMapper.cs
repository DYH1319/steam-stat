using ElectronNet.Models;
using SteamStat.Contracts.Ipc;
using SteamStat.Core.Features;
using SteamStat.Core.Features.Achievements;
using SteamStat.Core.Features.Friends;
using SteamStat.Core.Features.Friends.Contracts;
using SteamStat.Core.Features.Library;
using SteamStat.Core.Features.Login;
using SteamStat.Core.Http;
using SteamStat.Core.Steam;
using SteamStat.Core.Steam.Cache;
using SteamStat.Core.Steam.Gateway;
using SteamStat.Core.Steam.Session;
using CoreAppSettings = SteamStat.Core.Settings.AppSettings;
using CoreJobSettings = SteamStat.Core.Settings.UpdateAppRunningStatusJobSettings;

namespace ElectronNet.Hosting;

internal static class IpcDtoMapper
{
    internal static GlobalStatusDto? ToDto(GlobalStatus? value) => value == null ? null : new GlobalStatusDto
    {
        Id = value.Id,
        SteamPath = value.SteamPath,
        SteamExePath = value.SteamExePath,
        SteamPid = value.SteamPid,
        SteamClientDllPath = value.SteamClientDllPath,
        SteamClientDll64Path = value.SteamClientDll64Path,
        ActiveUserSteamId = value.ActiveUserSteamId,
        RunningAppId = value.RunningAppId,
        RefreshTime = value.RefreshTime,
        SteamUserRefreshTime = value.SteamUserRefreshTime,
        SteamAppRefreshTime = value.SteamAppRefreshTime
    };

    internal static SteamOperationalStatusDto ToDto(SteamOperationalStatus value) => new()
    {
        Connectivity = ToCamelCase(value.Connectivity),
        Dependencies = new[]
        {
            ToDto(SteamDependency.CmTransport, value.Dependencies.CmTransport),
            ToDto(SteamDependency.SteamWebApi, value.Dependencies.SteamWebApi),
            ToDto(SteamDependency.Store, value.Dependencies.Store),
            ToDto(SteamDependency.Cdn, value.Dependencies.Cdn),
            ToDto(SteamDependency.Community, value.Dependencies.Community),
            ToDto(SteamDependency.PublicData, value.Dependencies.PublicData),
            ToDto(SteamDependency.Download, value.Dependencies.Download)
        },
        Sessions = value.Sessions.Select(ToDto).ToArray(),
        Resources = value.Resources.Select(ToDto).ToArray(),
        ReauthenticationAccounts = value.ReauthenticationAccounts,
        ChangedAt = value.Dependencies.ChangedAt.ToUnixTimeSeconds()
    };

    private static SteamDependencyHealthDto ToDto(SteamDependency dependency, DependencyHealth value) => new()
    {
        Dependency = ToCamelCase(dependency),
        State = ToCamelCase(value.State),
        LastSuccessAt = value.LastSuccessAt?.ToUnixTimeSeconds(),
        LastFailureAt = value.LastFailureAt?.ToUnixTimeSeconds(),
        FailureKind = value.LastFailureKind?.ToString(),
        IsCircuitOpen = value.IsCircuitOpen,
        IsRateLimited = value.IsRateLimited
    };

    private static SteamSessionStatusDto ToDto(SteamSessionStatusSnapshot value) => new()
    {
        AccountName = value.AccountName,
        State = ToCamelCase(value.State),
        Generation = value.Generation,
        ReconnectAttempt = value.ReconnectAttempt,
        ErrorCode = value.ErrorCode,
        PersonaState = value.PersonaState
    };

    private static SteamResourceStatusDto ToDto(SteamResourceStatus value) => new()
    {
        ResourceKind = value.ResourceKind,
        AccountName = value.AccountName,
        Source = value.Source.HasValue ? ToCamelCase(value.Source.Value) : null,
        Freshness = value.Freshness.HasValue ? ToCamelCase(value.Freshness.Value) : null,
        LastSuccessfulUpdate = value.LastSuccessfulUpdate?.ToUnixTimeSeconds(),
        FailureKind = value.Failure?.ToString(),
        DiagnosticCode = value.DiagnosticCode
    };

    internal static SteamLibraryResultDto ToDto(SteamLibraryResult value) => new()
    {
        Status = ToCamelCase(value.Status),
        Accounts = value.Libraries
            .Select(pair => new SteamLibraryAccountSummaryDto
            {
                AccountName = pair.Key,
                GameCount = pair.Value.Count
            })
            .ToArray(),
        Resources = value.Resources.Select(ToDto).ToArray(),
        Cancelled = value.Cancelled
    };

    internal static SteamLibraryPageDto ToDto(SteamLibraryPage value) => new()
    {
        Total = value.Total,
        Items = value.Items.Select(ToDto).ToArray(),
        NextOffset = value.NextOffset
    };

    internal static SteamFriendsResultDto ToDto(SteamFriendsResult value) => new()
    {
        Status = ToCamelCase(value.Status),
        Accounts = value.Accounts.Select(account => ToDto(account)!).ToArray(),
        Resources = value.Resources.Select(ToDto).ToArray()
    };

    private static string ToCamelCase<T>(T value) where T : struct, Enum
    {
        var text = value.ToString();
        return $"{char.ToLowerInvariant(text[0])}{text[1..]}";
    }

    internal static SteamUserDto ToDto(SteamUser value) => new()
    {
        Id = value.Id,
        SteamId = value.SteamId,
        AccountId = value.AccountId,
        AccountName = value.AccountName,
        PersonaName = value.PersonaName,
        RememberPassword = value.RememberPassword,
        WantsOfflineMode = value.WantsOfflineMode,
        SkipOfflineModeWarning = value.SkipOfflineModeWarning,
        AllowAutoLogin = value.AllowAutoLogin,
        MostRecent = value.MostRecent,
        Timestamp = value.Timestamp,
        AvatarFull = value.AvatarFull,
        AvatarMedium = value.AvatarMedium,
        AvatarSmall = value.AvatarSmall,
        AnimatedAvatar = value.AnimatedAvatar,
        AvatarFrame = value.AvatarFrame,
        Level = value.Level,
        LevelClass = value.LevelClass
    };

    internal static SteamAppDto ToDto(SteamApp value) => new()
    {
        Id = value.Id,
        AppId = value.AppId,
        Name = value.Name,
        NameLocalized = value.NameLocalizedJson,
        Installed = value.Installed,
        InstallDir = value.InstallDir,
        InstallDirPath = value.InstallDirPath,
        AppOnDisk = value.AppOnDisk,
        AppOnDiskReal = value.AppOnDiskReal,
        IsRunning = value.IsRunning,
        Type = value.Type,
        Developer = value.Developer,
        Publisher = value.Publisher,
        SteamReleaseDate = value.SteamReleaseDate,
        IsFreeApp = value.IsFreeApp
    };

    internal static FriendStatusRecordDto ToDto(FriendStatusRecord value) => new()
    {
        Id = value.Id,
        AccountName = value.AccountName,
        FriendSteamId = value.FriendSteamId,
        FriendPersonaName = value.FriendPersonaName,
        ChangeType = value.ChangeType,
        PreviousValue = value.PreviousValue,
        CurrentValue = value.CurrentValue,
        Timestamp = value.Timestamp
    };

    internal static SteamFriendLibraryResultDto ToDto(string friendSteamId, SteamGatewayResult<SteamFriendLibrarySnapshot> value) => new()
    {
        Status = value.IsSuccess ? "success" : "failure",
        FriendSteamId = friendSteamId,
        Games = (value.Value?.Games ?? []).Select(game => new SteamFriendGameDto
        {
            AppId = game.AppId,
            Name = game.Name,
            PlaytimeForever = game.PlaytimeForever,
            Playtime2Weeks = game.Playtime2Weeks,
            RtimeLastPlayed = game.RtimeLastPlayed,
            HasCommunityVisibleStats = game.HasCommunityVisibleStats,
            AchievementTotal = game.AchievementTotal,
            AchievementUnlocked = game.AchievementUnlocked,
            AchievementPercentage = game.AchievementPercentage
        }).ToArray(),
        FetchedAt = value.FetchedAt?.ToUnixTimeSeconds(),
        Failure = value.Failure.HasValue ? ToCamelCase(value.Failure.Value) : null,
        DiagnosticCode = value.DiagnosticCode
    };

    internal static SteamFriendAchievementsResultDto ToDto(
        string friendSteamId,
        uint appId,
        SteamGatewayResult<SteamAchievementUnlockSnapshot> value) => new()
    {
        Status = value.IsSuccess ? "success" : "failure",
        FriendSteamId = friendSteamId,
        AppId = appId,
        Unlocks = (value.Value?.Entries ?? []).Select(entry => new SteamFriendAchievementUnlockDto
        {
            InternalName = entry.InternalName,
            IsUnlocked = entry.IsUnlocked,
            UnlockTimeUtc = entry.UnlockTimeUtc?.ToUnixTimeSeconds()
        }).ToArray(),
        Failure = value.Failure.HasValue ? ToCamelCase(value.Failure.Value) : null,
        DiagnosticCode = value.DiagnosticCode
    };

    internal static SteamLoginResultDto ToDto(SteamLoginResult value) => new()
    {
        Success = value.Success,
        AccountName = value.AccountName,
        Error = value.Error,
        ErrorCode = value.ErrorCode
    };

    internal static SteamLoginTokenDto ToDto(SteamLoginTokenSummary value) => new()
    {
        Id = value.Id,
        AccountName = value.AccountName,
        CreatedAt = value.CreatedAt,
        ExpiresAt = value.ExpiresAt,
        Aud = value.Aud,
        AutoLoginEnabled = value.AutoLoginEnabled,
        LoginPersonaState = value.LoginPersonaState
    };

    internal static SteamFriendsDataDto? ToDto(SteamFriendData? value) => value == null ? null : new SteamFriendsDataDto(
        value.AccountName,
        ToDto(value.CurrentUser),
        value.Friends.Select(ToDto).ToArray(),
        value.LastUpdateTime);

    internal static SteamFriendDto ToDto(SteamFriendInfo value) => new()
    {
        SteamId = value.SteamId,
        PersonaName = value.PersonaName,
        PersonaState = value.PersonaState,
        PersonaStateFlags = value.PersonaStateFlags,
        Relationship = value.Relationship,
        GameName = value.GameName,
        GameId = value.GameId,
        AvatarHash = value.AvatarHash,
        LastLogOff = value.LastLogOff,
        LastLogOn = value.LastLogOn,
        RichPresence = value.RichPresence,
        Level = value.Level,
        Nickname = value.Nickname
    };

    internal static SteamOwnedGameDto ToDto(SteamOwnedGame value) => new()
    {
        AppId = value.AppId,
        Name = value.Name,
        NameLocalized = value.NameLocalized,
        PlaytimeForever = value.PlaytimeForever,
        Playtime2Weeks = value.Playtime2Weeks,
        RtimeLastPlayed = value.RtimeLastPlayed,
        RtimeFirstPlayed = value.RtimeFirstPlayed,
        ImgIconUrl = value.ImgIconUrl,
        HasCommunityVisibleStats = value.HasCommunityVisibleStats,
        ContentDescriptorIds = value.ContentDescriptorIds,
        IsOwned = value.IsOwned,
        IsFamilyShared = value.IsFamilyShared,
        IsInWishlist = value.IsInWishlist,
        OwnerSteamIds = value.OwnerSteamIds,
        OwnerNames = value.OwnerNames,
        AchievementTotal = value.AchievementTotal,
        AchievementUnlocked = value.AchievementUnlocked,
        AchievementPercentage = value.AchievementPercentage
    };

    internal static SteamAchievementOverviewResultDto ToDto(SteamAchievementOverviewResult value) => new()
    {
        Status = "success",
        AccountName = value.AccountName,
        Games = value.Games.Select(ToDto).ToArray(),
        Source = value.ProgressState.Source.HasValue ? ToCamelCase(value.ProgressState.Source.Value) : null,
        Freshness = value.ProgressState.Freshness.HasValue ? ToCamelCase(value.ProgressState.Freshness.Value) : null,
        LastSuccessfulUpdate = value.ProgressState.LastSuccessfulUpdate?.ToUnixTimeSeconds(),
        Partial = value.IsPartial,
        Failure = value.ProgressState.Failure.HasValue ? ToCamelCase(value.ProgressState.Failure.Value) : null,
        DiagnosticCode = value.ProgressState.DiagnosticCode
    };

    private static SteamAchievementOverviewItemDto ToDto(SteamAchievementOverviewItem value) => new()
    {
        AppId = value.AppId,
        Name = value.Name,
        LocalizedName = value.LocalizedName,
        PlaytimeForever = value.PlaytimeForever,
        LastPlayedAt = value.LastPlayedAt,
        Progress = value.Progress == null ? null : ToDto(value.Progress)
    };

    private static SteamAchievementProgressDto ToDto(SteamAchievementAppProgressSnapshot value) => new()
    {
        AppId = value.AppId,
        Total = value.Total,
        Unlocked = value.Unlocked,
        Percentage = value.Percentage,
        BaseGameTotal = value.BaseGameTotal,
        GroupsCompletedBase = value.GroupsCompletedBase,
        GroupsTotalBase = value.GroupsTotalBase,
        GroupsCompletedDlc = value.GroupsCompletedDlc,
        GroupsTotalDlc = value.GroupsTotalDlc
    };

    internal static SteamAchievementGameResultDto ToDto(SteamAchievementGameResult value) => new()
    {
        Status = value.IsSuccess ? "success" : "failure",
        AppId = value.AppId,
        AppName = value.AppName,
        Language = value.Language,
        SchemaHash = value.SchemaHash,
        Achievements = value.Achievements.Select(ToDto).ToArray(),
        Groups = (value.Schema?.Groups ?? []).Where(group => !group.DeveloperOnly && group.IsPublic).Select(ToDto).ToArray(),
        Sets = value.Sets.Select(ToDto).ToArray(),
        OwnershipKnown = value.OwnershipKnown,
        Summary = ToDto(value.Summary),
        Source = value.SchemaState.Source.HasValue ? ToCamelCase(value.SchemaState.Source.Value) : null,
        Freshness = value.SchemaState.Freshness.HasValue ? ToCamelCase(value.SchemaState.Freshness.Value) : null,
        LastSuccessfulUpdate = value.SchemaState.LastSuccessfulUpdate?.ToUnixTimeSeconds(),
        Partial = value.IsPartial,
        Stale = value.IsStale,
        Failure = value.SchemaState.Failure.HasValue ? ToCamelCase(value.SchemaState.Failure.Value) : null,
        DiagnosticCode = value.SchemaState.DiagnosticCode,
        ProgressState = ToDto(value.ProgressState)
    };

    private static SteamAchievementDto ToDto(SteamAchievementEntry value) => new()
    {
        InternalKey = value.Definition.InternalKey,
        InternalName = value.Definition.InternalName,
        LocalizedName = value.Definition.LocalizedName,
        LocalizedDescription = value.Definition.LocalizedDescription,
        Icon = value.Definition.Icon,
        IconGray = value.Definition.IconGray,
        Hidden = value.Definition.Hidden,
        GlobalUnlockedPercent = value.Definition.GlobalUnlockedPercent,
        GroupId = value.Definition.GroupId,
        Archived = value.IsArchived,
        Counted = value.IsCounted,
        ProgressType = ToCamelCase(value.Definition.ProgressType),
        MinProgress = value.Definition.MinProgress,
        MaxProgress = value.Definition.MaxProgress,
        IsUnlocked = value.IsUnlocked,
        UnlockTimeUtc = value.UnlockTimeUtc?.ToUnixTimeSeconds(),
        IsRevealed = value.IsRevealed
    };

    private static SteamAchievementGroupDto ToDto(SteamAchievementGroup value) => new()
    {
        GroupId = value.GroupId,
        LocalizedName = value.LocalizedName,
        DlcAppId = value.DlcAppId,
        Archived = value.Archived,
        DeveloperOnly = value.DeveloperOnly,
        IsPublic = value.IsPublic,
        Order = value.Order,
        TotalAchievements = value.TotalAchievements,
        CompletionAchievements = value.CompletionAchievements
    };

    private static SteamAchievementSetDto ToDto(SteamAchievementSet value) => new()
    {
        GroupId = value.GroupId,
        LocalizedName = value.LocalizedName,
        DlcAppId = value.DlcAppId,
        Archived = value.Archived,
        Counted = value.Counted,
        Owned = value.Owned,
        Total = value.Total,
        Unlocked = value.Unlocked,
        AllTotal = value.AllTotal,
        Completed = value.Completed,
        CompletedAt = value.CompletedAt?.ToUnixTimeSeconds()
    };

    private static SteamAchievementSummaryDto ToDto(SteamAchievementSummary value) => new()
    {
        Total = value.Total,
        Unlocked = value.Unlocked,
        Unknown = value.Unknown,
        Percentage = value.Percentage,
        AllTotal = value.AllTotal,
        AllUnlocked = value.AllUnlocked
    };

    private static SteamAchievementResourceStateDto ToDto(SteamAchievementResourceState value) => new()
    {
        Source = value.Source.HasValue ? ToCamelCase(value.Source.Value) : null,
        Freshness = value.Freshness.HasValue ? ToCamelCase(value.Freshness.Value) : null,
        LastSuccessfulUpdate = value.LastSuccessfulUpdate?.ToUnixTimeSeconds(),
        Failure = value.Failure.HasValue ? ToCamelCase(value.Failure.Value) : null,
        DiagnosticCode = value.DiagnosticCode,
        HasValue = value.HasValue
    };

    internal static AppSettingsDto ToDto(CoreAppSettings value) => new()
    {
        AutoStart = value.AutoStart!.Value,
        SilentStart = value.SilentStart!.Value,
        AutoUpdate = value.AutoUpdate!.Value,
        Language = value.Language!,
        CloseAction = value.CloseAction!,
        HomePage = value.HomePage!,
        ColorScheme = value.ColorScheme!,
        ThemeColor = value.ThemeColor!,
        Radius = value.Radius!.Value,
        ZoomFactor = value.ZoomFactor!.Value,
        WindowMaterial = value.WindowMaterial!,
        ExperimentalFeatures = value.ExperimentalFeatures!.Value,
        UpdateAppRunningStatusJob = new UpdateAppRunningStatusJobSettingsDto(
            value.UpdateAppRunningStatusJob!.Enabled!.Value,
            value.UpdateAppRunningStatusJob.IntervalSeconds!.Value),
        SessionTracking = new SessionTrackingSettingsDto(
            value.SessionTracking!.AfkEnabled!.Value,
            value.SessionTracking.AfkThresholdMinutes!.Value,
            value.SessionTracking.MinDurationSeconds!.Value,
            value.SessionTracking.MergeGapSeconds!.Value,
            value.SessionTracking.ExcludedAppIds ?? []),
        Network = new NetworkSettingsDto
        {
            ProxyMode = SteamNetworkProfile.FormatMode(SteamNetworkProfile.ParseMode(value.Network?.ProxyMode)),
            ProxyUrl = value.Network?.ProxyUrl ?? "",
            CnOptimized = value.Network?.CnOptimized ?? false
        },
        Archive = new ArchiveSettingsDto
        {
            SaveBackupEnabled = value.Archive?.SaveBackupEnabled ?? false,
            SaveBackupIntervalHours = value.Archive?.SaveBackupIntervalHours ?? 6,
            SaveBackupOnSessionEnd = value.Archive?.SaveBackupOnSessionEnd ?? true,
            SaveBackupMaxTargetMb = value.Archive?.SaveBackupMaxTargetMb ?? 1024,
            SaveBackupKeepVersions = value.Archive?.SaveBackupKeepVersions ?? 0,
            ScreenshotIndexEnabled = value.Archive?.ScreenshotIndexEnabled ?? true,
            StartupSnapshotKeep = value.Archive?.StartupSnapshotKeep ?? 7,
            AnnualSealEnabled = value.Archive?.AnnualSealEnabled ?? true,
            WebCaptureEnabled = value.Archive?.WebCaptureEnabled ?? true,
            StoreCoversEnabled = value.Archive?.StoreCoversEnabled ?? true,
            StoreRegion = value.Archive?.StoreRegion ?? string.Empty
        },
        Analytics = new AnalyticsSettingsDto
        {
            DayBoundaryHour = value.Analytics?.DayBoundaryHour ?? 4,
            WeekStart = value.Analytics?.WeekStart ?? 1,
            HiddenAppIds = value.Analytics?.HiddenAppIds ?? [],
            RendererMigrated = value.Analytics?.RendererMigrated ?? false,
            PauseDays = value.Analytics?.PauseDays ?? 30,
            AbandonDays = value.Analytics?.AbandonDays ?? 90
        },
        Weekly = new WeeklySettingsDto
        {
            Enabled = value.Weekly?.Enabled ?? true,
            Delivery = value.Weekly?.Delivery ?? SteamStat.Core.Settings.WeeklyDelivery.Open,
            ExtraEnabled = value.Weekly?.ExtraEnabled ?? true,
            SteamIds = value.Weekly?.SteamIds ?? []
        },
        Accounts = new AccountSettingsDto
        {
            Mine = value.Accounts?.Mine ?? [],
            Confirmed = value.Accounts?.Confirmed ?? false
        },
        Memoir = new MemoirSettingsDto
        {
            PreviouslyOnEnabled = value.Memoir?.PreviouslyOnEnabled ?? true,
            PreviouslyOnDays = value.Memoir?.PreviouslyOnDays ?? 90,
            YearInReviewEnabled = value.Memoir?.YearInReviewEnabled ?? true
        },
        UpdateChannel = SteamStat.Core.Settings.UpdateChannels.Normalize(value.UpdateChannel),
        Diagnostics = new DiagnosticsSettingsDto
        {
            CrashReportsEnabled = value.Diagnostics?.CrashReportsEnabled ?? false
        },
        OnboardingCompleted = value.OnboardingCompleted ?? true,
        Assistant = new AssistantSettingsDto
        {
            Enabled = value.Assistant?.Enabled ?? false,
            Provider = SteamStat.Core.Settings.AssistantProviders.IsValid(value.Assistant?.Provider)
                ? value.Assistant!.Provider!
                : SteamStat.Core.Settings.AssistantProviders.Anthropic,
            Model = value.Assistant?.Model ?? string.Empty,
            BaseUrl = value.Assistant?.BaseUrl ?? string.Empty,
            Scopes = SteamStat.Core.Settings.ExternalScopes.Normalize(value.Assistant?.Scopes),
            WeeklyEditorial = value.Assistant?.WeeklyEditorial ?? true
        },
        LocalApi = new LocalApiSettingsDto
        {
            Enabled = value.LocalApi?.Enabled ?? false,
            Port = value.LocalApi?.Port ?? SteamStat.Core.Settings.LocalApiSettings.DefaultPort,
            Scopes = SteamStat.Core.Settings.ExternalScopes.Normalize(value.LocalApi?.Scopes),
            McpEnabled = value.LocalApi?.McpEnabled ?? true,
            MetricsEnabled = value.LocalApi?.MetricsEnabled ?? true,
            OverlayEnabled = value.LocalApi?.OverlayEnabled ?? true
        },
        Nintendo = new NintendoSettingsDto
        {
            Enabled = value.Nintendo?.Enabled ?? false,
            RiskAcknowledged = value.Nintendo?.RiskAcknowledged ?? false,
            PollMinutes = value.Nintendo?.PollMinutes ?? 15,
            HiddenTitleIds = value.Nintendo?.HiddenTitleIds ?? []
        },
        StreamerMode = value.StreamerMode ?? false
    };

    internal static IReadOnlyList<RichPresenceCoverageDto> ToRichPresenceCoverage(SteamStat.Core.Features.Friends.SteamFriendsService service)
        => service.GetRichPresenceAccounts()
            .Select(account => (Account: account, Coverage: service.GetRichPresenceCoverage(account)))
            .Where(item => item.Coverage != null)
            .Select(item => new RichPresenceCoverageDto
            {
                AccountName = item.Account,
                Since = item.Coverage!.Since,
                PushUpdates = item.Coverage.PushUpdates,
                PollResponses = item.Coverage.PollResponses,
                RecordedChanges = item.Coverage.RecordedChanges,
                ChangesCaughtByPoll = item.Coverage.ChangesCaughtByPoll,
                TrackedPresences = item.Coverage.TrackedPresences,
                LastPushAt = item.Coverage.LastPushAt,
                LastPollAt = item.Coverage.LastPollAt
            })
            .ToList();

    internal static CoreAppSettings ToCore(AppSettingsPatchDto value) => new()
    {
        AutoStart = value.AutoStart,
        SilentStart = value.SilentStart,
        AutoUpdate = value.AutoUpdate,
        Language = value.Language,
        CloseAction = value.CloseAction,
        HomePage = value.HomePage,
        ColorScheme = value.ColorScheme,
        ThemeColor = value.ThemeColor,
        Radius = value.Radius,
        ZoomFactor = value.ZoomFactor,
        WindowMaterial = value.WindowMaterial,
        ExperimentalFeatures = value.ExperimentalFeatures,
        UpdateAppRunningStatusJob = value.UpdateAppRunningStatusJob == null ? null : new CoreJobSettings
        {
            Enabled = value.UpdateAppRunningStatusJob.Enabled,
            IntervalSeconds = value.UpdateAppRunningStatusJob.IntervalSeconds
        },
        SessionTracking = value.SessionTracking == null ? null : new SteamStat.Core.Settings.SessionTrackingSettings
        {
            AfkEnabled = value.SessionTracking.AfkEnabled,
            AfkThresholdMinutes = value.SessionTracking.AfkThresholdMinutes,
            MinDurationSeconds = value.SessionTracking.MinDurationSeconds,
            MergeGapSeconds = value.SessionTracking.MergeGapSeconds,
            ExcludedAppIds = value.SessionTracking.ExcludedAppIds?.ToList()
        },
        Network = value.Network == null ? null : new SteamStat.Core.Settings.NetworkSettings
        {
            ProxyMode = value.Network.ProxyMode,
            ProxyUrl = value.Network.ProxyUrl?.Trim(),
            CnOptimized = value.Network.CnOptimized
        },
        Archive = value.Archive == null ? null : new SteamStat.Core.Settings.ArchiveSettings
        {
            SaveBackupEnabled = value.Archive.SaveBackupEnabled,
            SaveBackupIntervalHours = value.Archive.SaveBackupIntervalHours,
            SaveBackupOnSessionEnd = value.Archive.SaveBackupOnSessionEnd,
            SaveBackupMaxTargetMb = value.Archive.SaveBackupMaxTargetMb,
            SaveBackupKeepVersions = value.Archive.SaveBackupKeepVersions,
            ScreenshotIndexEnabled = value.Archive.ScreenshotIndexEnabled,
            StartupSnapshotKeep = value.Archive.StartupSnapshotKeep,
            AnnualSealEnabled = value.Archive.AnnualSealEnabled,
            WebCaptureEnabled = value.Archive.WebCaptureEnabled,
            StoreCoversEnabled = value.Archive.StoreCoversEnabled,
            StoreRegion = value.Archive.StoreRegion
        },
        Analytics = value.Analytics == null ? null : new SteamStat.Core.Settings.AnalyticsSettings
        {
            DayBoundaryHour = value.Analytics.DayBoundaryHour,
            WeekStart = value.Analytics.WeekStart,
            HiddenAppIds = value.Analytics.HiddenAppIds?.ToList(),
            RendererMigrated = value.Analytics.RendererMigrated,
            PauseDays = value.Analytics.PauseDays,
            AbandonDays = value.Analytics.AbandonDays
        },
        Weekly = value.Weekly == null ? null : new SteamStat.Core.Settings.WeeklySettings
        {
            Enabled = value.Weekly.Enabled,
            Delivery = value.Weekly.Delivery,
            ExtraEnabled = value.Weekly.ExtraEnabled,
            SteamIds = value.Weekly.SteamIds?.ToList()
        },
        Accounts = value.Accounts == null ? null : new SteamStat.Core.Settings.AccountSettings
        {
            Mine = value.Accounts.Mine?.ToList(),
            Confirmed = value.Accounts.Confirmed
        },
        Memoir = value.Memoir == null ? null : new SteamStat.Core.Settings.MemoirSettings
        {
            PreviouslyOnEnabled = value.Memoir.PreviouslyOnEnabled,
            PreviouslyOnDays = value.Memoir.PreviouslyOnDays,
            YearInReviewEnabled = value.Memoir.YearInReviewEnabled
        },
        UpdateChannel = value.UpdateChannel,
        Diagnostics = value.Diagnostics == null ? null : new SteamStat.Core.Settings.DiagnosticsSettings
        {
            CrashReportsEnabled = value.Diagnostics.CrashReportsEnabled
        },
        OnboardingCompleted = value.OnboardingCompleted,
        Assistant = value.Assistant == null ? null : new SteamStat.Core.Settings.AssistantSettings
        {
            Enabled = value.Assistant.Enabled,
            Provider = value.Assistant.Provider,
            Model = value.Assistant.Model?.Trim(),
            BaseUrl = value.Assistant.BaseUrl?.Trim(),
            Scopes = value.Assistant.Scopes?.ToList(),
            WeeklyEditorial = value.Assistant.WeeklyEditorial
        },
        LocalApi = value.LocalApi == null ? null : new SteamStat.Core.Settings.LocalApiSettings
        {
            Enabled = value.LocalApi.Enabled,
            Port = value.LocalApi.Port,
            Scopes = value.LocalApi.Scopes?.ToList(),
            McpEnabled = value.LocalApi.McpEnabled,
            MetricsEnabled = value.LocalApi.MetricsEnabled,
            OverlayEnabled = value.LocalApi.OverlayEnabled
        },
        Nintendo = value.Nintendo == null ? null : new SteamStat.Core.Settings.NintendoSettings
        {
            Enabled = value.Nintendo.Enabled,
            RiskAcknowledged = value.Nintendo.RiskAcknowledged,
            PollMinutes = value.Nintendo.PollMinutes,
            HiddenTitleIds = value.Nintendo.HiddenTitleIds?.ToList()
        },
        StreamerMode = value.StreamerMode
    };

    internal static CrashReportDto ToDto(SteamStat.Core.Diagnostics.CrashReport value) => new()
    {
        Id = value.Id,
        Fingerprint = value.Fingerprint,
        Source = value.Source,
        Kind = value.Kind,
        ExceptionType = value.ExceptionType,
        Message = value.Message,
        StackTrace = value.StackTrace,
        AppVersion = value.AppVersion,
        Os = value.Os,
        Distribution = value.Distribution,
        FirstSeenAt = value.FirstSeenAt,
        LastSeenAt = value.LastSeenAt,
        Count = value.Count,
        Status = value.Status,
        SubmittedAt = value.SubmittedAt,
        UploadedAt = value.UploadedAt
    };

    internal static NetworkDiagnosticsDto ToDto(NetworkDiagnosticsReport value) => new()
    {
        RanAt = value.RanAt.ToUnixTimeSeconds(),
        ProxyMode = SteamNetworkProfile.FormatMode(value.Profile.ProxyMode),
        ProxyUrl = value.Profile.ProxyUri?.GetLeftPart(UriPartial.Authority),
        EffectiveProxy = value.EffectiveProxy,
        SystemProxySource = value.Profile.ProxyMode == SteamProxyMode.System ? value.Profile.SystemProxy.Source : null,
        CnOptimized = value.Profile.CnOptimized,
        CnTimeoutsActive = value.StartupCnOptimized,
        CmTransport = value.CmWebSocket ? "webSocket" : "tcp",
        Probes = value.Probes.Select(probe => new NetworkProbeDto
        {
            Id = probe.Id,
            Category = probe.Category,
            Target = probe.Target,
            Status = ToCamelCase(probe.Status),
            LatencyMs = probe.LatencyMs,
            HttpStatus = probe.HttpStatus,
            ErrorCode = probe.ErrorCode,
            ErrorMessage = probe.ErrorMessage,
            ViaProxy = probe.ViaProxy
        }).ToArray(),
        RecentFailures = value.RecentFailures.Select(failure => new NetworkFailureDto
        {
            Dependency = ToCamelCase(failure.Dependency),
            FailureKind = ToCamelCase(failure.Kind),
            DiagnosticCode = failure.DiagnosticCode,
            IsCircuitOpen = failure.IsCircuitOpen,
            IsRateLimited = failure.IsRateLimited,
            At = failure.At.ToUnixTimeSeconds()
        }).ToArray()
    };
}
