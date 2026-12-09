using ElectronNet.Models;
using SteamStat.Contracts.Ipc;

namespace ElectronNet.Services;

internal static class ScreenshotDtos
{
    internal static ScreenshotDto ToDto(ScreenshotArchive row) => new()
    {
        Id = row.Id,
        AppId = (int)row.AppId,
        SteamId = row.SteamId,
        FileName = row.FileName,
        FilePath = row.FilePath,
        ThumbnailPath = row.ThumbnailPath,
        TakenAt = row.TakenAt,
        FileSize = row.FileSize,
        Width = row.Width,
        Height = row.Height,
        Caption = row.Caption,
        Missing = row.MissingSince != null || row.FilePath.Length == 0,
        Remote = row.FilePath.Length == 0
    };
}
