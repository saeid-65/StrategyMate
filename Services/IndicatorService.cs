using FacioQuo.Stock.Indicators;
using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// Adapter between DailyClosingPrice (our model) and the
/// FacioQuo.Stock.Indicators library.
///
/// We use the Batch (Series) style because we always calculate on a
/// complete historical dataset (backtesting). The library also offers
/// Buffer lists and Stream hubs for incremental/live data [citation:2],
/// but those are not needed for backtesting.
/// </summary>
public class IndicatorService : IIndicatorService
{
    // ========================================================================
    // SMA
    // ========================================================================
    public List<double?> Sma(IReadOnlyList<DailyClosingPrice> prices, int period)
    {
        var bars = ToBars(prices);
        var results = bars.ToSma(period);

        return results.Select(r => r.Sma).ToList();
    }

    // ========================================================================
    // RSI
    // ========================================================================
    public List<double?> Rsi(IReadOnlyList<DailyClosingPrice> prices, int period)
    {
        var bars = ToBars(prices);
        var results = bars.ToRsi(period);

        return results.Select(r => r.Rsi).ToList();
    }

    // ========================================================================
    // Adapter: DailyClosingPrice → Bar
    // ========================================================================
    /// <summary>
    /// Converts our price model to the library's Bar type.
    /// Uses FullyAdjustedClose as the Close price (back-adjusted for
    /// corporate actions), and falls back to AdjustedClosingPrice when
    /// FullyAdjustedClose is null.
    /// </summary>
    private static List<Bar> ToBars(IReadOnlyList<DailyClosingPrice> prices)
    {
        return prices
            .OrderBy(p => p.TradeDate)
            .Select(p => new Bar(
                p.TradeDate,
                (decimal)(p.FullyAdjustedOpen  ?? p.AdjustedClosingPrice),
                (decimal)(p.FullyAdjustedHigh  ?? p.AdjustedClosingPrice),
                (decimal)(p.FullyAdjustedLow   ?? p.AdjustedClosingPrice),
                (decimal)(p.FullyAdjustedClose ?? p.AdjustedClosingPrice),
                (decimal)(p.TotalVolume ?? 0)))
            .ToList();
    }
}