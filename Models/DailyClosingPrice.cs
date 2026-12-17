namespace StrategyMate.Models;

/// <summary>
/// A single day's closing price for an instrument.
/// Persistence is handled by MarketDataService (DuckDB).
/// </summary>
public class DailyClosingPrice
{
    public long SymbolId { get; set; }
    public string InstrumentCode { get; set; } = string.Empty;
    public DateTime TradeDate { get; set; }

    // ---- Raw prices (as returned by TSETMC) ----
    public double ClosingPrice { get; set; }
    public double AdjustedClosingPrice { get; set; }

    // ---- Fully adjusted OHLC (back-adjusted to today's price level) ----
    public double? FullyAdjustedOpen { get; set; }
    public double? FullyAdjustedHigh { get; set; }
    public double? FullyAdjustedLow { get; set; }
    public double? FullyAdjustedClose { get; set; }
    public double? AdjustmentFactor { get; set; }

    // ---- Other OHLCV fields ----
    public double? FirstPrice { get; set; }
    public double? YesterdayPrice { get; set; }
    public double? MinPrice { get; set; }
    public double? MaxPrice { get; set; }
    public double? PriceChange { get; set; }
    public long? TotalTrades { get; set; }
    public long? TotalVolume { get; set; }
    public double? TotalValue { get; set; }
}