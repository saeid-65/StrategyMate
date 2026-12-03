using StrategyMate.Models;

namespace StrategyMate.Services;

public interface IMarketDataService
{
    /// <summary>
    /// Replaces all stored prices for the given symbol with the supplied
    /// list, inside a single transaction. Idempotent and safe to call
    /// repeatedly. Cancellation is honored.
    /// </summary>
    Task UpsertPricesAsync(
        long symbolId,
        string instrumentCode,
        IEnumerable<DailyClosingPrice> prices,
        CancellationToken ct = default);

    Task<List<DailyClosingPrice>> GetPricesAsync(string instrumentCode);

    Task<long> CountAsync(string instrumentCode);

    Task DeletePricesAsync(string instrumentCode);
}