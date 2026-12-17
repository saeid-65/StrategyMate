using DuckDB.NET.Data.Mapping;
using StrategyMate.Models;

namespace StrategyMate.Data;

/// <summary>
/// Maps DailyClosingPrice properties to daily_closing_prices columns
/// in the exact order they appear in the table schema.
/// </summary>
public class DailyClosingPriceMap : DuckDBAppenderMap<DailyClosingPrice>
{
    public DailyClosingPriceMap()
    {
        Map(p => p.SymbolId);                            // 0: symbol_id
        Map(p => p.InstrumentCode);                      // 1: instrument_code
        Map(p => DateOnly.FromDateTime(p.TradeDate));    // 2: trade_date
        Map(p => p.ClosingPrice);                        // 3: closing_price
        Map(p => p.AdjustedClosingPrice);                // 4: adjusted_closing_price
        Map(p => p.FullyAdjustedClose);                  // 5: fully_adjusted_close
        Map(p => p.AdjustmentFactor);                    // 6: adjustment_factor
        Map(p => p.FirstPrice);                          // 7: first_price
        Map(p => p.YesterdayPrice);                      // 8: yesterday_price
        Map(p => p.MinPrice);                            // 9: min_price
        Map(p => p.MaxPrice);                            // 10: max_price
        Map(p => p.PriceChange);                         // 11: price_change
        Map(p => p.TotalTrades);                         // 12: total_trades
        Map(p => p.TotalVolume);                         // 13: total_volume
        Map(p => p.TotalValue);                          // 14: total_value
    }
}