namespace StrategyMate.Models;

/// <summary>
/// A single day's closing price for an instrument.
/// Plain POCO — persistence is handled by MarketDataService (DuckDB),
/// not by EF Core.
/// </summary>
public class DailyClosingPrice
{
    /// <summary>FK to SYMBOLS.ID in SQLite (populated by the service).</summary>
    public long SymbolId { get; set; }

    /// <summary>TSETMC instrument code (duplicated here for readability).</summary>
    public string InstrumentCode { get; set; } = string.Empty;

    /// <summary>Trading date (Gregorian).</summary>
    public DateTime TradeDate { get; set; }

    public decimal ClosingPrice { get; set; }
    public decimal AdjustedClosingPrice { get; set; }
    public decimal? FirstPrice { get; set; }
    public decimal? YesterdayPrice { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public decimal? PriceChange { get; set; }
    public long? TotalTrades { get; set; }
    public long? TotalVolume { get; set; }
    public decimal? TotalValue { get; set; }
}