using DuckDB.NET.Data.Mapping;
using StrategyMate.Models;

namespace StrategyMate.Data;

public class DailyClosingPriceMap : DuckDBAppenderMap<DailyClosingPrice>
{
    public DailyClosingPriceMap()
    {
        Map(p => p.SymbolId);                            // 0
        Map(p => p.InstrumentCode);                      // 1
        Map(p => DateOnly.FromDateTime(p.TradeDate));    // 2
        Map(p => p.ClosingPrice);                        // 3
        Map(p => p.AdjustedClosingPrice);                // 4
        Map(p => p.FullyAdjustedOpen);                   // 5
        Map(p => p.FullyAdjustedHigh);                   // 6
        Map(p => p.FullyAdjustedLow);                    // 7
        Map(p => p.FullyAdjustedClose);                  // 8
        Map(p => p.AdjustmentFactor);                    // 9
        Map(p => p.FirstPrice);                          // 10
        Map(p => p.YesterdayPrice);                      // 11
        Map(p => p.MinPrice);                            // 12
        Map(p => p.MaxPrice);                            // 13
        Map(p => p.PriceChange);                         // 14
        Map(p => p.TotalTrades);                         // 15
        Map(p => p.TotalVolume);                         // 16
        Map(p => p.TotalValue);                          // 17
    }
}