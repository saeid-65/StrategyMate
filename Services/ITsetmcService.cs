using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// Fetches raw market data from the TSETMC public API.
/// </summary>
public interface ITsetmcService
{
    /// <summary>
    /// Returns the daily closing prices for the given instrument.
    /// The API response is normalized into <see cref="DailyClosingPrice"/>
    /// objects (SymbolId is left at 0 and must be filled in by the caller).
    /// </summary>
    Task<List<DailyClosingPrice>> GetClosingPricesAsync(string instrumentCode);
}