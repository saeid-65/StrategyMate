namespace StrategyMate.Models;

/// <summary>
/// The complete result of a single backtest run.
/// </summary>
public class BacktestResult
{
    public string StrategyName { get; set; } = string.Empty;
    public string InstrumentCode { get; set; } = string.Empty;
    public string SymbolName { get; set; } = string.Empty;

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    /// <summary>Initial capital in Rials.</summary>
    public decimal InitialCapital { get; set; }

    /// <summary>Final equity in Rials.</summary>
    public decimal FinalEquity { get; set; }

    /// <summary>All completed trades (buy → sell pairs).</summary>
    public List<Trade> Trades { get; set; } = new();

    /// <summary>
    /// Signals that actually participated in a trade (i.e. the first Buy
    /// after a flat position and the first Sell after an open position).
    /// Use this list — not the raw signal list — when annotating charts
    /// so the markers match the trades table.
    /// </summary>
    public List<Signal> EffectiveSignals { get; set; } = new();

    /// <summary>Equity curve sampled at each bar (date + equity).</summary>
    public List<EquityPoint> EquityCurve { get; set; } = new();

    // ---- Metrics ----
    public decimal TotalReturnPct { get; set; }
    public double CagrPct { get; set; }
    public decimal MaxDrawdownPct { get; set; }
    public double SharpeRatio { get; set; }
    public double WinRatePct { get; set; }
    public double ProfitFactor { get; set; }
    public int TotalTrades { get; set; }
}

/// <summary>
/// A completed round-trip trade: buy at EntryDate, sell at ExitDate.
/// </summary>
public class Trade
{
    public DateTime EntryDate { get; set; }
    public decimal EntryPrice { get; set; }

    public DateTime ExitDate { get; set; }
    public decimal ExitPrice { get; set; }

    public decimal Quantity { get; set; }   // number of shares
    public decimal Profit { get; set; }     // ExitValue - EntryValue
    public decimal ProfitPct { get; set; }  // Profit / EntryValue * 100
}

/// <summary>
/// One point on the equity curve.
/// </summary>
public record EquityPoint(DateTime Date, decimal Equity);