using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using StrategyMate.Models;
using StrategyMate.Helpers;

namespace StrategyMate.Services;

/// <summary>
/// Combines two TSETMC endpoints into a single list of adjustment events:
///
///   1. ClosingPrice/GetPriceAdjustList/{code}
///      → cash dividend adjustments (pClosing vs pClosingNotAdjusted)
///
///   2. Instrument/GetInstrumentShareChange/{code}
///      → capital increase / decrease (shares before vs after)
///
/// The two lists are merged by date. When a cash dividend and a capital
/// change happen on the same date (or within a few days of each other),
/// their factors are combined into a single event.
/// </summary>
public class PriceAdjustmentService : IPriceAdjustmentService
{
    private readonly HttpClient _http;
    private readonly ILogger<PriceAdjustmentService> _logger;

    // Dates within this window are considered "the same event".
    // TSETMC sometimes reports the cash-dividend date one or two days
    // off from the capital-change date for the same corporate action.
    private static readonly TimeSpan DateMergeWindow = TimeSpan.FromDays(3);

    public PriceAdjustmentService(
        HttpClient http,
        ILogger<PriceAdjustmentService> logger)
    {
        _http = http;
        _logger = logger;
    }

    // ========================================================================
    // GetEventsAsync
    // ========================================================================
    public async Task<List<AdjustmentEvent>> GetEventsAsync(
        string instrumentCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(instrumentCode))
            return new List<AdjustmentEvent>();

        // Fetch both sources in parallel.
        var cashTask = FetchCashDividendsAsync(instrumentCode, ct);
        var capitalTask = FetchCapitalChangesAsync(instrumentCode, ct);

        await Task.WhenAll(cashTask, capitalTask);

        var cashEvents = cashTask.Result;
        var capitalEvents = capitalTask.Result;

        // Merge by date.
        return MergeEvents(cashEvents, capitalEvents);
    }

    // ========================================================================
    // Apply
    // ========================================================================
    public List<DailyClosingPrice> Apply(
    IEnumerable<DailyClosingPrice> prices,
    IEnumerable<AdjustmentEvent> events)
    {
        var sortedPrices = prices.OrderBy(p => p.TradeDate).ToList();
        var sortedEvents = events.OrderBy(e => e.Date).ToList();

        foreach (var price in sortedPrices)
        {
            double factor = 1.0;

            foreach (var ev in sortedEvents)
            {
                if (ev.Date > price.TradeDate)
                    factor *= ev.TotalFactor;
            }

            price.AdjustmentFactor = factor;

            // Round the fully adjusted OHLC to the nearest integer (Rial).
            // Prices on the Tehran Stock Exchange are always whole Rials,
            // so keeping decimals would only create noise for display and
            // backtesting.
            price.FullyAdjustedClose = Math.Round(price.AdjustedClosingPrice * factor);
            price.FullyAdjustedOpen = price.FirstPrice is null ? null : Math.Round(price.FirstPrice.Value * factor);
            price.FullyAdjustedHigh = price.MaxPrice is null ? null : Math.Round(price.MaxPrice.Value * factor);
            price.FullyAdjustedLow = price.MinPrice is null ? null : Math.Round(price.MinPrice.Value * factor);
        }

        return sortedPrices;
    }

    // ========================================================================
    // Cash dividends (GetPriceAdjustList)
    // ========================================================================
    private async Task<List<AdjustmentEvent>> FetchCashDividendsAsync(
        string instrumentCode, CancellationToken ct)
    {
        var url =
            $"https://cdn.tsetmc.com/api/ClosingPrice/GetPriceAdjustList/{instrumentCode}";

        try
        {
            var json = await _http.GetStringAsync(url, ct);

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var response = JsonSerializer.Deserialize<TsetmcAdjustResponse>(json, options);

            var rows = response?.PriceAdjust ?? new List<TsetmcAdjustRow>();

            return rows.Select(r => new AdjustmentEvent
            {
                Date = ParseDate(r.DEven),
                CashFactor = r.PClosingNotAdjusted == 0
                    ? 1.0
                    : r.PClosing / r.PClosingNotAdjusted,
                CapitalFactor = 1.0,
                Description = "Cash dividend",
            }).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to fetch cash dividend list for {Code}; continuing with no cash events.",
                instrumentCode);
            return new List<AdjustmentEvent>();
        }
    }

    // ========================================================================
    // Capital changes (GetInstrumentShareChange)
    // ========================================================================
    private async Task<List<AdjustmentEvent>> FetchCapitalChangesAsync(
        string instrumentCode, CancellationToken ct)
    {
        var url =
            $"https://cdn.tsetmc.com/api/Instrument/GetInstrumentShareChange/{instrumentCode}";

        try
        {
            var json = await _http.GetStringAsync(url, ct);

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var response = JsonSerializer.Deserialize<TsetmcShareChangeResponse>(json, options);

            var rows = response?.InstrumentShareChange ?? new List<TsetmcShareChangeRow>();

            return rows
                .Where(r => r.NumberOfShareOld > 0 && r.NumberOfShareNew > 0
                            && r.NumberOfShareOld != r.NumberOfShareNew)
                .Select(r => new AdjustmentEvent
                {
                    Date = ParseDate(r.DEven),
                    CashFactor = 1.0,
                    CapitalFactor = (double)r.NumberOfShareOld / r.NumberOfShareNew,
                    Description = r.NumberOfShareNew > r.NumberOfShareOld
                        ? $"Capital increase ({r.NumberOfShareOld} → {r.NumberOfShareNew})"
                        : $"Capital decrease ({r.NumberOfShareOld} → {r.NumberOfShareNew})",
                })
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to fetch capital change list for {Code}; continuing with no capital events.",
                instrumentCode);
            return new List<AdjustmentEvent>();
        }
    }

    // ========================================================================
    // Merge cash and capital events by date
    // ========================================================================
    private static List<AdjustmentEvent> MergeEvents(
        List<AdjustmentEvent> cashEvents,
        List<AdjustmentEvent> capitalEvents)
    {
        var merged = new List<AdjustmentEvent>();
        var used = new HashSet<AdjustmentEvent>();

        // For each capital event, find a cash event within the merge window.
        foreach (var cap in capitalEvents)
        {
            var matchingCash = cashEvents
                .Where(c => !used.Contains(c) && Math.Abs((c.Date - cap.Date).TotalDays) <= DateMergeWindow.TotalDays)
                .OrderBy(c => Math.Abs((c.Date - cap.Date).TotalDays))
                .FirstOrDefault();

            if (matchingCash is not null)
            {
                used.Add(matchingCash);
                merged.Add(new AdjustmentEvent
                {
                    Date = cap.Date,   // prefer the capital-change date
                    CashFactor = matchingCash.CashFactor,
                    CapitalFactor = cap.CapitalFactor,
                    Description = $"{cap.Description} + {matchingCash.Description}",
                });
            }
            else
            {
                merged.Add(cap);
            }
        }

        // Add cash events that were not matched to any capital event.
        foreach (var cash in cashEvents)
        {
            if (!used.Contains(cash))
                merged.Add(cash);
        }

        return merged.OrderBy(e => e.Date).ToList();
    }

    // ========================================================================
    // Helpers
    // ========================================================================
    private static DateTime ParseDate(int yyyymmdd)
    {
        return DateTime.ParseExact(
            yyyymmdd.ToString(),
            "yyyyMMdd",
            CultureInfo.InvariantCulture);
    }

    // ========================================================================
    // DTOs — cash dividend endpoint
    // ========================================================================

    private sealed class TsetmcAdjustResponse
    {
        [JsonPropertyName("priceAdjust")]
        public List<TsetmcAdjustRow>? PriceAdjust { get; set; }
    }

    private sealed class TsetmcAdjustRow
    {
        [JsonPropertyName("dEven")] public int DEven { get; set; }
        [JsonPropertyName("pClosing")] public double PClosing { get; set; }
        [JsonPropertyName("pClosingNotAdjusted")] public double PClosingNotAdjusted { get; set; }
    }

    // ========================================================================
    // DTOs — capital change endpoint
    // ========================================================================

    private sealed class TsetmcShareChangeResponse
    {
        [JsonPropertyName("instrumentShareChange")]
        public List<TsetmcShareChangeRow>? InstrumentShareChange { get; set; }
    }

    private sealed class TsetmcShareChangeRow
    {
        [JsonPropertyName("dEven")]
        public int DEven { get; set; }

        [JsonPropertyName("numberOfShareOld")]
        [JsonConverter(typeof(FlexibleLongConverter))]
        public long NumberOfShareOld { get; set; }

        [JsonPropertyName("numberOfShareNew")]
        [JsonConverter(typeof(FlexibleLongConverter))]
        public long NumberOfShareNew { get; set; }
    }
}