using System.Text.Json;
using System.Text.Json.Serialization;
using StrategyMate.Helpers;
using StrategyMate.Models;

namespace StrategyMate.Services;

public class TsetmcService : ITsetmcService
{
    private readonly HttpClient _http;
    private readonly ILogger<TsetmcService> _logger;

    public TsetmcService(HttpClient http, ILogger<TsetmcService> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<List<DailyClosingPrice>> GetClosingPricesAsync(string instrumentCode)
    {
        if (string.IsNullOrWhiteSpace(instrumentCode))
            return new List<DailyClosingPrice>();

        var url = $"https://cdn.tsetmc.com/api/ClosingPrice/GetClosingPriceDailyList/{instrumentCode}/0";

        _logger.LogInformation("Fetching closing prices: {Url}", url);

        var json = await _http.GetStringAsync(url);

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        var response = JsonSerializer.Deserialize<TsetmcResponse>(json, options);
        var rows = response?.ClosingPriceDaily ?? new List<TsetmcRow>();

        return rows.Select(r => new DailyClosingPrice
        {
            InstrumentCode       = instrumentCode,
            TradeDate            = ParseDate(r.DEven),
            ClosingPrice         = r.PClosing,
            AdjustedClosingPrice = r.PDrCotVal,
            FirstPrice           = r.PriceFirst,
            YesterdayPrice       = r.PriceYesterday,
            MinPrice             = r.PriceMin,
            MaxPrice             = r.PriceMax,
            PriceChange          = r.PriceChange,
            TotalTrades          = r.ZTotTran,
            TotalVolume          = r.QTotTran5J,
            TotalValue           = r.QTotCap,
        }).ToList();
    }

    private static DateTime ParseDate(int yyyymmdd)
    {
        return DateTime.ParseExact(
            yyyymmdd.ToString(),
            "yyyyMMdd",
            System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---- DTOs ----

    private sealed class TsetmcResponse
    {
        [JsonPropertyName("closingPriceDaily")]
        public List<TsetmcRow>? ClosingPriceDaily { get; set; }
    }

    private sealed class TsetmcRow
    {
        [JsonPropertyName("dEven")]         public int DEven { get; set; }
        [JsonPropertyName("pClosing")]      public decimal PClosing { get; set; }
        [JsonPropertyName("pDrCotVal")]     public decimal PDrCotVal { get; set; }
        [JsonPropertyName("priceFirst")]    public decimal? PriceFirst { get; set; }
        [JsonPropertyName("priceYesterday")] public decimal? PriceYesterday { get; set; }
        [JsonPropertyName("priceMin")]      public decimal? PriceMin { get; set; }
        [JsonPropertyName("priceMax")]      public decimal? PriceMax { get; set; }
        [JsonPropertyName("priceChange")]   public decimal? PriceChange { get; set; }

        // These are the ones that sometimes arrive as floating point.
        [JsonPropertyName("zTotTran")]
        [JsonConverter(typeof(NullableLongConverter))]
        public long? ZTotTran { get; set; }

        [JsonPropertyName("qTotTran5J")]
        [JsonConverter(typeof(NullableLongConverter))]
        public long? QTotTran5J { get; set; }

        [JsonPropertyName("qTotCap")]       public decimal? QTotCap { get; set; }
    }
}