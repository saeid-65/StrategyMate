using StrategyMate.Models;
using DuckDB.NET.Data.Mapping;

namespace StrategyMate.Data;

/// <summary>
/// Maps DailyClosingPrice properties to daily_closing_prices columns
/// in the exact order they appear in the table schema.
/// Used by DuckDB's Mapped Appender for type-safe bulk inserts.
///
/// IMPORTANT: The order of Map() calls MUST match the column order
/// in the DuckDB table, otherwise the appender will throw a type
/// mismatch exception at creation time.
/// </summary>
public class DailyClosingPriceMap : DuckDBAppenderMap<DailyClosingPrice>
{
    public DailyClosingPriceMap()
    {
        // The DuckDB table uses DATE for trade_date.
        // DuckDB.NET maps .NET DateTime to TIMESTAMP and DateOnly to DATE,
        // so we must map a DateOnly value to satisfy the type check.
        Map(p => p.SymbolId);               // 0: symbol_id        BIGINT
        Map(p => p.InstrumentCode);         // 1: instrument_code  VARCHAR
        Map(p => DateOnly.FromDateTime(p.TradeDate)); // 2: trade_date DATE
        Map(p => p.ClosingPrice);           // 3: closing_price    DOUBLE
        Map(p => p.AdjustedClosingPrice);   // 4: adjusted_closing_price DOUBLE
        Map(p => p.FirstPrice);             // 5: first_price      DOUBLE
        Map(p => p.YesterdayPrice);         // 6: yesterday_price  DOUBLE
        Map(p => p.MinPrice);               // 7: min_price        DOUBLE
        Map(p => p.MaxPrice);               // 8: max_price        DOUBLE
        Map(p => p.PriceChange);            // 9: price_change     DOUBLE
        Map(p => p.TotalTrades);            // 10: total_trades    BIGINT
        Map(p => p.TotalVolume);            // 11: total_volume    BIGINT
        Map(p => p.TotalValue);             // 12: total_value     DOUBLE
    }
}