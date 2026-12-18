using StrategyMate.Models;

namespace StrategyMate.Services.Strategies;

/// <summary>
/// Classic RSI crossover strategy:
///   - Buy  when RSI crosses above the oversold level (default 30).
///   - Sell when RSI crosses below the overbought level (default 70).
///
/// A "cross" means the previous value was on the other side of the
/// threshold and the current value is on this side, so we don't
/// re-fire the same signal on every bar.
/// </summary>
public class RsiCrossoverStrategy : IStrategy
{
    private readonly IIndicatorService _indicators;

    public int Period { get; }
    public double Oversold { get; }
    public double Overbought { get; }

    public string Name => $"RSI({Period}) Crossover ({Oversold}/{Overbought})";

    public RsiCrossoverStrategy(
        IIndicatorService indicators,
        int period = 14,
        double oversold = 30,
        double overbought = 70)
    {
        _indicators = indicators;
        Period = period;
        Oversold = oversold;
        Overbought = overbought;
    }

    public List<Signal> Execute(IReadOnlyList<DailyClosingPrice> prices)
    {
        var signals = new List<Signal>();
        if (prices.Count < Period + 1) return signals;

        var rsi = _indicators.Rsi(prices, Period);
        var ordered = prices.OrderBy(p => p.TradeDate).ToList();

        for (var i = 1; i < ordered.Count; i++)
        {
            var prev = rsi[i - 1];
            var curr = rsi[i];

            if (prev is null || curr is null) continue;

            var price = (decimal)(ordered[i].FullyAdjustedClose
                                  ?? ordered[i].AdjustedClosingPrice);

            if (prev.Value <= Oversold && curr.Value > Oversold)
            {
                signals.Add(new Signal
                {
                    Date = ordered[i].TradeDate,
                    Type = SignalType.Buy,
                    Price = price,
                    Reason = $"RSI crossed above {Oversold}",
                });
            }
            else if (prev.Value >= Overbought && curr.Value < Overbought)
            {
                signals.Add(new Signal
                {
                    Date = ordered[i].TradeDate,
                    Type = SignalType.Sell,
                    Price = price,
                    Reason = $"RSI crossed below {Overbought}",
                });
            }
        }

        // Ensure chronological order.
        return signals.OrderBy(s => s.Date).ToList();
    }
}