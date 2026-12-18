using StrategyMate.Models;
using StrategyMate.Services.Strategies;

namespace StrategyMate.Services.Backtest;

public class BacktestEngine : IBacktestEngine
{
    private readonly IMarketDataService _marketData;
    private readonly ISymbolService _symbols;
    private readonly ILogger<BacktestEngine> _logger;

    public BacktestEngine(
        IMarketDataService marketData,
        ISymbolService symbols,
        ILogger<BacktestEngine> logger)
    {
        _marketData = marketData;
        _symbols = symbols;
        _logger = logger;
    }

    // ========================================================================
    // RunAsync
    // ========================================================================
    public async Task<BacktestResult> RunAsync(
        string instrumentCode,
        IStrategy strategy,
        decimal initialCapital,
        CancellationToken ct = default)
    {
        var symbol = await _symbols.GetSymbolAsync(instrumentCode);
        var prices = await _marketData.GetPricesAsync(instrumentCode);

        prices = prices
            .Where(p => (p.TotalVolume ?? 0) > 0)
            .OrderBy(p => p.TradeDate)
            .ToList();

        if (prices.Count == 0)
        {
            return new BacktestResult
            {
                StrategyName = strategy.Name,
                InstrumentCode = instrumentCode,
                SymbolName = symbol?.SymbolName ?? instrumentCode,
                InitialCapital = initialCapital,
                FinalEquity = initialCapital,
            };
        }

        // ---- 1. Generate raw signals ----
        var rawSignals = strategy.Execute(prices)
            .OrderBy(s => s.Date)
            .ToList();

        // ---- 2. Simulate trades and build the equity curve in one pass ----
        // Both are computed together so the curve and the trades table are
        // guaranteed to be consistent.
        var (trades, effectiveSignals, equityCurve) =
            Simulate(prices, rawSignals, initialCapital);

        // ---- 3. Final equity ----
        var finalEquity = equityCurve.Count > 0
            ? equityCurve.Last().Equity
            : initialCapital;

        var totalReturnPct = initialCapital == 0
            ? 0
            : (finalEquity - initialCapital) / initialCapital * 100m;

        var startDate = prices.First().TradeDate;
        var endDate = prices.Last().TradeDate;
        var years = Math.Max((endDate - startDate).TotalDays / 365.25, 0.01);

        var cagr = initialCapital == 0
            ? 0
            : (Math.Pow((double)(finalEquity / initialCapital), 1.0 / years) - 1.0) * 100.0;

        var maxDrawdown = ComputeMaxDrawdownPct(equityCurve);
        var sharpe = ComputeSharpe(equityCurve);
        var winRate = trades.Count == 0
            ? 0
            : trades.Count(t => t.Profit > 0) / (double)trades.Count * 100.0;
        var profitFactor = ComputeProfitFactor(trades);

        _logger.LogInformation(
            "Backtest {Strategy} on {Code}: trades={Trades}, return={Return:F2}%, " +
            "maxDD={MaxDD:F2}%, sharpe={Sharpe:F2}, winRate={WinRate:F1}%",
            strategy.Name, instrumentCode, trades.Count, totalReturnPct,
            maxDrawdown, sharpe, winRate);

        return new BacktestResult
        {
            StrategyName = strategy.Name,
            InstrumentCode = instrumentCode,
            SymbolName = symbol?.SymbolName ?? instrumentCode,
            StartDate = startDate,
            EndDate = endDate,
            InitialCapital = initialCapital,
            FinalEquity = finalEquity,
            Trades = trades,
            EffectiveSignals = effectiveSignals,
            EquityCurve = equityCurve,
            TotalReturnPct = totalReturnPct,
            CagrPct = cagr,
            MaxDrawdownPct = maxDrawdown,
            SharpeRatio = sharpe,
            WinRatePct = winRate,
            ProfitFactor = profitFactor,
            TotalTrades = trades.Count,
        };
    }

    // ========================================================================
    // Simulate: walk prices once, open/close positions, build equity curve
    // ========================================================================
    /// <summary>
    /// Simulates the strategy day by day.
    ///
    /// Rules:
    ///   - On a Buy signal: invest ALL available cash at the signal price.
    ///   - On a Sell signal: sell the entire position at the signal price.
    ///   - No commission, no slippage.
    ///   - Between trades, equity = cash + quantity × close (mark-to-market).
    /// </summary>
    private static (List<Trade> Trades, List<Signal> EffectiveSignals,
                    List<EquityPoint> EquityCurve)
        Simulate(List<DailyClosingPrice> prices, List<Signal> signals,
                 decimal initialCapital)
    {
        var trades = new List<Trade>();
        var effective = new List<Signal>();
        var curve = new List<EquityPoint>();

        // Signals grouped by date for fast lookup.
        var signalsByDate = signals
            .GroupBy(s => s.Date)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Type).ToList());

        decimal cash = initialCapital;
        decimal holding = 0m;                 // number of shares
        Signal? openBuy = null;

        foreach (var p in prices)
        {
            var close = (decimal)(p.FullyAdjustedClose ?? p.AdjustedClosingPrice);

            // Process any signals on this date.
            if (signalsByDate.TryGetValue(p.TradeDate, out var todaysSignals))
            {
                foreach (var s in todaysSignals)
                {
                    if (s.Type == SignalType.Buy && holding == 0 && s.Price > 0)
                    {
                        // Invest ALL cash.
                        holding = cash / s.Price;
                        cash = 0m;
                        openBuy = s;
                        effective.Add(s);
                    }
                    else if (s.Type == SignalType.Sell && holding > 0 && openBuy is not null)
                    {
                        // Sell the entire position.
                        var proceeds = holding * s.Price;
                        var profit = proceeds - (openBuy.Price * holding);
                        var profitPct = openBuy.Price == 0
                            ? 0
                            : (s.Price - openBuy.Price) / openBuy.Price * 100m;

                        trades.Add(new Trade
                        {
                            EntryDate = openBuy.Date,
                            EntryPrice = openBuy.Price,
                            ExitDate = s.Date,
                            ExitPrice = s.Price,
                            Quantity = holding,
                            Profit = profit,
                            ProfitPct = profitPct,
                        });

                        effective.Add(s);
                        cash = proceeds;
                        holding = 0m;
                        openBuy = null;
                    }
                }
            }

            // Mark-to-market equity.
            var equity = cash + holding * close;
            curve.Add(new EquityPoint(p.TradeDate, equity));
        }

        return (trades, effective, curve);
    }

    // ========================================================================
    // Metrics
    // ========================================================================
    private static decimal ComputeMaxDrawdownPct(List<EquityPoint> curve)
    {
        if (curve.Count == 0) return 0;
        decimal peak = curve[0].Equity;
        decimal maxDd = 0;

        foreach (var pt in curve)
        {
            if (pt.Equity > peak) peak = pt.Equity;
            var dd = peak == 0 ? 0 : (peak - pt.Equity) / peak * 100m;
            if (dd > maxDd) maxDd = dd;
        }

        return maxDd;
    }

    private static double ComputeSharpe(List<EquityPoint> curve)
    {
        if (curve.Count < 2) return 0;

        var returns = new List<double>();
        for (var i = 1; i < curve.Count; i++)
        {
            var prev = curve[i - 1].Equity;
            if (prev == 0) continue;
            returns.Add((double)((curve[i].Equity - prev) / prev));
        }

        if (returns.Count == 0) return 0;

        var avg = returns.Average();
        var variance = returns.Sum(r => Math.Pow(r - avg, 2)) / returns.Count;
        var stdDev = Math.Sqrt(variance);

        if (stdDev == 0) return 0;

        return avg / stdDev * Math.Sqrt(252);
    }

    private static double ComputeProfitFactor(List<Trade> trades)
    {
        var grossProfit = trades.Where(t => t.Profit > 0).Sum(t => t.Profit);
        var grossLoss = trades.Where(t => t.Profit < 0).Sum(t => -t.Profit);

        if (grossLoss == 0) return grossProfit > 0 ? double.PositiveInfinity : 0;
        return (double)(grossProfit / grossLoss);
    }
}