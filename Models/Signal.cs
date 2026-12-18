namespace StrategyMate.Models;

/// <summary>
/// A trading signal produced by a strategy.
/// </summary>
public class Signal
{
    /// <summary>Date the signal was generated (end of day).</summary>
    public DateTime Date { get; set; }

    /// <summary>Buy or Sell.</summary>
    public SignalType Type { get; set; }

    /// <summary>
    /// Suggested execution price. Typically the close of the signal day
    /// (or the open of the next day in a more conservative backtest).
    /// </summary>
    public decimal Price { get; set; }

    /// <summary>
    /// Optional human-readable reason (e.g. "RSI crossed above 30").
    /// Useful for debugging and for showing in the UI.
    /// </summary>
    public string? Reason { get; set; }
}

public enum SignalType
{
    Buy,
    Sell,
}