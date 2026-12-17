namespace StrategyMate.Models;

/// <summary>
/// A single corporate action that changed the price level.
/// Events are produced by combining two TSETMC endpoints:
///   - GetPriceAdjustList         → cash dividend adjustments
///   - GetInstrumentShareChange   → capital increase / decrease
///
/// An event may carry a cash factor, a capital factor, or both
/// (when a cash dividend and a capital change happen on the same date).
/// </summary>
public class AdjustmentEvent
{
    /// <summary>Event date (the ex-date of the corporate action).</summary>
    public DateTime Date { get; set; }

    /// <summary>
    /// Factor for cash dividend adjustment.
    /// 1.0 means no cash dividend.
    /// </summary>
    public double CashFactor { get; set; } = 1.0;

    /// <summary>
    /// Factor for capital increase / decrease.
    /// 1.0 means no capital change.
    /// For a 60% capital increase (100 → 160 shares) this is 100/160 = 0.625.
    /// </summary>
    public double CapitalFactor { get; set; } = 1.0;

    /// <summary>
    /// Combined factor for this event (cash × capital).
    /// </summary>
    public double TotalFactor => CashFactor * CapitalFactor;

    /// <summary>
    /// Optional debug / audit info — not used in calculations.
    /// </summary>
    public string? Description { get; set; }
}