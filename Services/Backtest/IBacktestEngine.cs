using StrategyMate.Models;
using StrategyMate.Services.Strategies;

namespace StrategyMate.Services.Backtest;

/// <summary>
/// Runs a strategy on a symbol's historical prices and returns
/// the full backtest result (trades + metrics).
/// </summary>
public interface IBacktestEngine
{
    Task<BacktestResult> RunAsync(
        string instrumentCode,
        IStrategy strategy,
        decimal initialCapital,
        CancellationToken ct = default);
}