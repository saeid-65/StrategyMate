using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// Calculates technical indicators on a series of daily closing prices.
/// Wraps the FacioQuo.Stock.Indicators library so callers work with
/// DailyClosingPrice instead of the library's Bar type.
/// </summary>
public interface IIndicatorService
{
    /// <summary>
    /// Simple Moving Average over the given period.
    /// Returns one value per input bar (null during warmup).
    /// </summary>
    List<double?> Sma(IReadOnlyList<DailyClosingPrice> prices, int period);

    /// <summary>
    /// Relative Strength Index over the given period.
    /// Returns one value per input bar (null during warmup).
    /// </summary>
    List<double?> Rsi(IReadOnlyList<DailyClosingPrice> prices, int period);
}