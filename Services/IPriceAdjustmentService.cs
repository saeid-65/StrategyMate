using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// Fetches corporate-action events from TSETMC (cash dividends and
/// capital changes) and computes fully adjusted closing prices.
/// </summary>
public interface IPriceAdjustmentService
{
    /// <summary>
    /// Returns the merged list of adjustment events for a symbol,
    /// ordered by date ascending.
    /// </summary>
    Task<List<AdjustmentEvent>> GetEventsAsync(
        string instrumentCode, CancellationToken ct = default);

    /// <summary>
    /// Applies the given events to the supplied prices and fills in
    /// FullyAdjustedClose and AdjustmentFactor on each row.
    /// </summary>
    List<DailyClosingPrice> Apply(
        IEnumerable<DailyClosingPrice> prices,
        IEnumerable<AdjustmentEvent> events);
}