using DuckDB.NET.Data;
using StrategyMate.Data;
using StrategyMate.Models;

namespace StrategyMate.Services;

public class MarketDataService : IMarketDataService
{
    private readonly MarketDbContext _db;
    private readonly IPriceAdjustmentService _adjustment;
    private readonly ILogger<MarketDataService> _logger;

    // DuckDB is a single-writer database. Serialize write operations
    // to avoid "database is locked" errors when multiple requests arrive concurrently.
    private static readonly SemaphoreSlim _writeLock = new(1, 1);

    public MarketDataService(
        MarketDbContext db,
        IPriceAdjustmentService adjustment,
        ILogger<MarketDataService> logger)
    {
        _db = db;
        _adjustment = adjustment;
        _logger = logger;
    }

    // ========================================================================
    // FullReplaceAsync
    // ========================================================================
    public async Task FullReplaceAsync(
        long symbolId, string instrumentCode,
        IEnumerable<DailyClosingPrice> prices,
        CancellationToken ct = default)
    {
        var list = prices as IList<DailyClosingPrice> ?? prices.ToList();
        if (list.Count == 0) return;

        // Fetch adjustment events and apply them before inserting.
        var events = await _adjustment.GetEventsAsync(instrumentCode, ct);
        var adjusted = _adjustment.Apply(list, events);

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = _db.CreateConnection();
            await using var transaction = await conn.BeginTransactionAsync(ct);

            await using (var del = conn.CreateCommand())
            {
                del.Transaction = transaction;
                del.CommandText =
                    "DELETE FROM daily_closing_prices WHERE symbol_id = $sid";
                del.Parameters.Add(new DuckDBParameter("sid", symbolId));
                await del.ExecuteNonQueryAsync(ct);
            }

            using (var appender = conn.CreateAppender<DailyClosingPrice, DailyClosingPriceMap>("daily_closing_prices"))
            {
                appender.AppendRecords(adjusted);
            }

            await transaction.CommitAsync(ct);

            _logger.LogInformation(
                "FullReplace: inserted {Count} rows for {Code} (events={Events})",
                adjusted.Count, instrumentCode, events.Count);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    // ========================================================================
    // IncrementalSyncAsync
    // ========================================================================
    public async Task<int> IncrementalSyncAsync(
        long symbolId, string instrumentCode,
        IEnumerable<DailyClosingPrice> prices,
        DateTime? sinceDate,
        CancellationToken ct = default)
    {
        var events = await _adjustment.GetEventsAsync(instrumentCode, ct);

        // If any adjustment event happened after the last synced date, we
        // must rebuild the whole history — the factor for older rows changed.
        var latestEventDate = events.Count > 0
            ? events.Max(e => e.Date)
            : DateTime.MinValue;

        if (sinceDate is not null && latestEventDate > sinceDate.Value)
        {
            _logger.LogInformation(
                "Adjustment event after {Since:yyyy-MM-dd} for {Code}; " +
                "falling back to full replace.",
                sinceDate.Value, instrumentCode);

            await FullReplaceAsync(symbolId, instrumentCode, prices, ct);
            return (prices as IList<DailyClosingPrice>)?.Count ?? prices.Count();
        }

        // Otherwise, only new rows are inserted. The factor for new rows
        // uses only events that happened AFTER each row's trade date,
        // which we compute on the filtered subset.
        var list = prices
            .Where(p => sinceDate is null || p.TradeDate.Date > sinceDate.Value.Date)
            .ToList();

        if (list.Count == 0) return 0;

        var adjusted = _adjustment.Apply(list, events);

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = _db.CreateConnection();
            await using var transaction = await conn.BeginTransactionAsync(ct);

            using (var appender = conn.CreateAppender<DailyClosingPrice, DailyClosingPriceMap>("daily_closing_prices"))
            {
                appender.AppendRecords(adjusted);
            }

            await transaction.CommitAsync(ct);

            _logger.LogInformation(
                "IncrementalSync: inserted {Count} new rows for {Code}",
                adjusted.Count, instrumentCode);

            return adjusted.Count;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    // ========================================================================
    // GetPricesAsync, CountAsync, DeletePricesAsync
    // ========================================================================
    public async Task<List<DailyClosingPrice>> GetPricesAsync(string instrumentCode)
    {
        await using var conn = _db.CreateConnection();
        await using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT
                symbol_id, instrument_code, trade_date,
                closing_price, adjusted_closing_price,
                fully_adjusted_open, fully_adjusted_high,
                fully_adjusted_low, fully_adjusted_close,
                adjustment_factor,
                first_price, yesterday_price,
                min_price, max_price, price_change,
                total_trades, total_volume, total_value
            FROM daily_closing_prices
            WHERE instrument_code = $code
            ORDER BY trade_date ASC;
            """;
        cmd.Parameters.Add(new DuckDBParameter("code", instrumentCode));

        var result = new List<DailyClosingPrice>();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new DailyClosingPrice
            {
                SymbolId = reader.GetInt64(0),
                InstrumentCode = reader.GetString(1),
                TradeDate = reader.GetDateTime(2),
                ClosingPrice = reader.GetDouble(3),
                AdjustedClosingPrice = reader.GetDouble(4),
                FullyAdjustedOpen = reader.IsDBNull(5) ? null : reader.GetDouble(5),
                FullyAdjustedHigh = reader.IsDBNull(6) ? null : reader.GetDouble(6),
                FullyAdjustedLow = reader.IsDBNull(7) ? null : reader.GetDouble(7),
                FullyAdjustedClose = reader.IsDBNull(8) ? null : reader.GetDouble(8),
                AdjustmentFactor = reader.IsDBNull(9) ? null : reader.GetDouble(9),
                FirstPrice = reader.IsDBNull(10) ? null : reader.GetDouble(10),
                YesterdayPrice = reader.IsDBNull(11) ? null : reader.GetDouble(11),
                MinPrice = reader.IsDBNull(12) ? null : reader.GetDouble(12),
                MaxPrice = reader.IsDBNull(13) ? null : reader.GetDouble(13),
                PriceChange = reader.IsDBNull(14) ? null : reader.GetDouble(14),
                TotalTrades = reader.IsDBNull(15) ? null : reader.GetInt64(15),
                TotalVolume = reader.IsDBNull(16) ? null : reader.GetInt64(16),
                TotalValue = reader.IsDBNull(17) ? null : reader.GetDouble(17),
            });
        }

        return result;
    }

    public async Task<long> CountAsync(string instrumentCode)
    {
        await using var conn = _db.CreateConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT COUNT(*) FROM daily_closing_prices WHERE instrument_code = $code";
        cmd.Parameters.Add(new DuckDBParameter("code", instrumentCode));
        var scalar = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(scalar);
    }

    public async Task DeletePricesAsync(string instrumentCode)
    {
        await _writeLock.WaitAsync();
        try
        {
            await using var conn = _db.CreateConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "DELETE FROM daily_closing_prices WHERE instrument_code = $code";
            cmd.Parameters.Add(new DuckDBParameter("code", instrumentCode));
            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            _writeLock.Release();
        }
    }
}