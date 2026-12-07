using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SteamStat.Core.Circle;

namespace ElectronNet.Services;

/// <summary>交换卡的读取（圈子和交换卡服务共用）。</summary>
internal static class ExchangeCardStore
{
    /// <summary>每个人的全部卡（最新的在前）。存的时候已经校验过，读的时候再过一遍：旧版本存下的卡也按现在的规则裁。</summary>
    internal static async Task<IReadOnlyList<CardPayload>> LoadCardsAsync(AppDbContext db, CancellationToken cancellationToken)
        => (await db.ExchangeCardTable.AsNoTracking().OrderByDescending(row => row.GeneratedAt).Select(row => row.Payload).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(Parse)
            .OfType<CardPayload>()
            .ToList();

    internal static CardPayload? Parse(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<CardPayload>(payload, ExchangeCardCodec.Json) is { } card ? ExchangeCardCodec.Sanitize(card) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
