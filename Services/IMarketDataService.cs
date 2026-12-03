using StrategyMate.Models;

namespace StrategyMate.Services;

public interface IMarketDataService
{
    /// <summary>
    /// Full replace: deletes all existing rows for the symbol, then
    /// inserts the supplied list. Used for the initial sync or when
    /// the user explicitly requests a full refresh.
    /// </summary>
    Task FullReplaceAsync(
        long symbolId, string instrumentCode,
        IEnumerable<DailyClosingPrice> prices,
        CancellationToken ct = default);

    /// <summary>
    /// Incremental: inserts only rows whose TradeDate is strictly
    /// greater than <paramref name="sinceDate"/>. Existing rows are
    /// left untouched.
    /// Returns the number of rows actually inserted.
    /// </summary>
    Task<int> IncrementalSyncAsync(
        long symbolId, string instrumentCode,
        IEnumerable<DailyClosingPrice> prices,
        DateTime? sinceDate,
        CancellationToken ct = default);

    Task<List<DailyClosingPrice>> GetPricesAsync(string instrumentCode);
    Task<long> CountAsync(string instrumentCode);
    Task DeletePricesAsync(string instrumentCode);
}