using StrategyMate.Models;

namespace StrategyMate.Services.Strategies;

/// <summary>
/// A technical trading strategy.
/// Implementations receive the full price history and return the list
/// of signals they would have generated. The backtest engine is
/// responsible for turning those signals into trades and computing
/// performance metrics.
///
/// Strategies must be <b>look-ahead free</b>: a signal for day T may
/// only use data up to and including day T.
/// </summary>
public interface IStrategy
{
    /// <summary>Human-readable strategy name (shown in the UI).</summary>
    string Name { get; }

    /// <summary>
    /// Runs the strategy on the given price series and returns all
    /// generated signals, ordered by date ascending.
    /// </summary>
    List<Signal> Execute(IReadOnlyList<DailyClosingPrice> prices);
}