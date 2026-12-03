using DuckDB.NET.Data;
using StrategyMate.Data;
using StrategyMate.Models;

namespace StrategyMate.Services;

public class MarketDataService : IMarketDataService
{
    private readonly MarketDbContext _db;
    private readonly ILogger<MarketDataService> _logger;

    // DuckDB is a single-writer database. Serialize write operations
    // to avoid "database is locked" errors when multiple requests
    // arrive concurrently.
    private static readonly SemaphoreSlim _writeLock = new(1, 1);

    public MarketDataService(MarketDbContext db, ILogger<MarketDataService> logger)
    {
        _db = db;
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

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = _db.CreateConnection();
            await using var transaction = await conn.BeginTransactionAsync(ct);

            // ---- DELETE existing rows ----
            await using (var del = conn.CreateCommand())
            {
                del.Transaction = transaction;
                del.CommandText =
                    "DELETE FROM daily_closing_prices WHERE symbol_id = $sid";
                del.Parameters.Add(new DuckDBParameter("sid", symbolId));
                await del.ExecuteNonQueryAsync(ct);
            }

            // ---- INSERT all rows via Mapped Appender ----
            // The appender validates types at creation and flushes
            // buffered rows when disposed.
            using (var appender = conn.CreateAppender<DailyClosingPrice, DailyClosingPriceMap>("daily_closing_prices"))
            {
                appender.AppendRecords(list);
            }

            await transaction.CommitAsync(ct);

            _logger.LogInformation(
                "FullReplace: inserted {Count} rows for {Code} (ID={Id})",
                list.Count, instrumentCode, symbolId);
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
        // Filter to only rows strictly newer than the last synced date.
        var list = prices
            .Where(p => sinceDate is null || p.TradeDate.Date > sinceDate.Value.Date)
            .ToList();

        if (list.Count == 0) return 0;

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = _db.CreateConnection();
            await using var transaction = await conn.BeginTransactionAsync(ct);

            using (var appender = conn.CreateAppender<DailyClosingPrice, DailyClosingPriceMap>("daily_closing_prices"))
            {
                appender.AppendRecords(list);
            }

            await transaction.CommitAsync(ct);

            _logger.LogInformation(
                "IncrementalSync: inserted {Count} new rows for {Code} (ID={Id})",
                list.Count, instrumentCode, symbolId);

            return list.Count;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    // ========================================================================
    // GetPricesAsync
    // ========================================================================
    public async Task<List<DailyClosingPrice>> GetPricesAsync(string instrumentCode)
    {
        await using var conn = _db.CreateConnection();
        await using var cmd = conn.CreateCommand();

        cmd.CommandText = """
            SELECT
                symbol_id, instrument_code, trade_date,
                closing_price, adjusted_closing_price,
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
                SymbolId             = reader.GetInt64(0),
                InstrumentCode       = reader.GetString(1),
                TradeDate            = reader.GetDateTime(2),
                ClosingPrice         = reader.GetDouble(3),
                AdjustedClosingPrice = reader.GetDouble(4),
                FirstPrice           = reader.IsDBNull(5)  ? null : reader.GetDouble(5),
                YesterdayPrice       = reader.IsDBNull(6)  ? null : reader.GetDouble(6),
                MinPrice             = reader.IsDBNull(7)  ? null : reader.GetDouble(7),
                MaxPrice             = reader.IsDBNull(8)  ? null : reader.GetDouble(8),
                PriceChange          = reader.IsDBNull(9)  ? null : reader.GetDouble(9),
                TotalTrades          = reader.IsDBNull(10) ? null : reader.GetInt64(10),
                TotalVolume          = reader.IsDBNull(11) ? null : reader.GetInt64(11),
                TotalValue           = reader.IsDBNull(12) ? null : reader.GetDouble(12),
            });
        }

        return result;
    }

    // ========================================================================
    // CountAsync
    // ========================================================================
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

    // ========================================================================
    // DeletePricesAsync
    // ========================================================================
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