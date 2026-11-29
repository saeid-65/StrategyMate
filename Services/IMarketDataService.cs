using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// Reads and writes daily closing prices stored in DuckDB.
/// </summary>
public interface IMarketDataService
{
    /// <summary>
    /// Replaces all stored prices for the given symbol with the supplied
    /// list. Existing rows for that symbol are deleted first, so this is
    /// idempotent and safe to call repeatedly (e.g., to refresh data).
    /// </summary>
    Task UpsertPricesAsync(long symbolId, string instrumentCode,
                          IEnumerable<DailyClosingPrice> prices);

    /// <summary>
    /// Returns all stored prices for a symbol, ordered by date ascending.
    /// </summary>
    Task<List<DailyClosingPrice>> GetPricesAsync(string instrumentCode);

    /// <summary>
    /// Returns the number of stored records for a symbol.
    /// </summary>
    Task<long> CountAsync(string instrumentCode);

    /// <summary>
    /// Deletes all stored prices for a symbol.
    /// </summary>
    Task DeletePricesAsync(string instrumentCode);
}