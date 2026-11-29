using DuckDB.NET.Data;
using DuckDB.NET.Native;
using StrategyMate.Data;
using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// ADO.NET implementation of <see cref="IMarketDataService"/> backed by DuckDB.
/// EF Core is not used here because DuckDB's EF provider is still immature;
/// raw ADO.NET is simpler and gives us full control over batching.
/// </summary>
public class MarketDataService : IMarketDataService
{
    private readonly MarketDbContext _db;
    private readonly ILogger<MarketDataService> _logger;

    // DuckDB is a single-writer database. Serialize write operations at the
    // service level to avoid "database is locked" errors when multiple
    // requests arrive concurrently (e.g., two users clicking refresh).
    private static readonly SemaphoreSlim _writeLock = new(1, 1);

    public MarketDataService(MarketDbContext db, ILogger<MarketDataService> logger)
    {
        _db = db;
        _logger = logger;
    }


    // ========================================================================
    // UpsertPricesAsync
    // ========================================================================
    public async Task UpsertPricesAsync(
     long symbolId, string instrumentCode, IEnumerable<DailyClosingPrice> prices)
    {
        var list = prices.ToList();
        if (list.Count == 0) return;

        await _writeLock.WaitAsync();
        try
        {
            await using var conn = _db.CreateConnection();

            // Step 1: delete existing rows
            await using (var del = conn.CreateCommand())
            {
                del.CommandText =
                    "DELETE FROM daily_closing_prices WHERE symbol_id = $sid";
                del.Parameters.Add(
                    new DuckDBParameter("sid", symbolId));
                await del.ExecuteNonQueryAsync();
            }

            // Step 2: insert new rows
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
            INSERT INTO daily_closing_prices (
                symbol_id, instrument_code, trade_date,
                closing_price, adjusted_closing_price,
                first_price, yesterday_price,
                min_price, max_price, price_change,
                total_trades, total_volume, total_value
            ) VALUES (
                $sid, $code, $date,
                $closing, $adj,
                $first, $yesterday,
                $min, $max, $change,
                $trades, $volume, $value
            );
            """;

            // Build parameters with names WITHOUT '$'.
            // DuckDB.NET matches them to the '$name' placeholders in the SQL.
            var pSid = new DuckDBParameter("sid", DuckDBType.BigInt);
            var pCode = new DuckDBParameter("code", DuckDBType.Varchar);
            var pDate = new DuckDBParameter("date", DuckDBType.Date);
            var pClosing = new DuckDBParameter("closing", DuckDBType.Double);
            var pAdj = new DuckDBParameter("adj", DuckDBType.Double);
            var pFirst = new DuckDBParameter("first", DuckDBType.Double);
            var pYesterday = new DuckDBParameter("yesterday", DuckDBType.Double);
            var pMin = new DuckDBParameter("min", DuckDBType.Double);
            var pMax = new DuckDBParameter("max", DuckDBType.Double);
            var pChange = new DuckDBParameter("change", DuckDBType.Double);
            var pTrades = new DuckDBParameter("trades", DuckDBType.BigInt);
            var pVolume = new DuckDBParameter("volume", DuckDBType.BigInt);
            var pValue = new DuckDBParameter("value", DuckDBType.Double);

            cmd.Parameters.Add(pSid);
            cmd.Parameters.Add(pCode);
            cmd.Parameters.Add(pDate);
            cmd.Parameters.Add(pClosing);
            cmd.Parameters.Add(pAdj);
            cmd.Parameters.Add(pFirst);
            cmd.Parameters.Add(pYesterday);
            cmd.Parameters.Add(pMin);
            cmd.Parameters.Add(pMax);
            cmd.Parameters.Add(pChange);
            cmd.Parameters.Add(pTrades);
            cmd.Parameters.Add(pVolume);
            cmd.Parameters.Add(pValue);

            foreach (var p in list)
            {
                pSid.Value = symbolId;
                pCode.Value = instrumentCode;
                pDate.Value = p.TradeDate.Date;
                pClosing.Value = (double)p.ClosingPrice;
                pAdj.Value = (double)p.AdjustedClosingPrice;
                pFirst.Value = p.FirstPrice is null ? (object)DBNull.Value : (double)p.FirstPrice.Value;
                pYesterday.Value = p.YesterdayPrice is null ? (object)DBNull.Value : (double)p.YesterdayPrice.Value;
                pMin.Value = p.MinPrice is null ? (object)DBNull.Value : (double)p.MinPrice.Value;
                pMax.Value = p.MaxPrice is null ? (object)DBNull.Value : (double)p.MaxPrice.Value;
                pChange.Value = p.PriceChange is null ? (object)DBNull.Value : (double)p.PriceChange.Value;
                pTrades.Value = p.TotalTrades is null ? (object)DBNull.Value : p.TotalTrades.Value;
                pVolume.Value = p.TotalVolume is null ? (object)DBNull.Value : p.TotalVolume.Value;
                pValue.Value = p.TotalValue is null ? (object)DBNull.Value : (double)p.TotalValue.Value;

                await cmd.ExecuteNonQueryAsync();
            }

            _logger.LogInformation(
                "Upserted {Count} prices for {Code} (ID={Id})",
                list.Count, instrumentCode, symbolId);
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
        cmd.Parameters.Add(
            new DuckDBParameter { ParameterName = "code", Value = instrumentCode });

        var result = new List<DailyClosingPrice>();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new DailyClosingPrice
            {
                SymbolId             = reader.GetInt64(0),
                InstrumentCode       = reader.GetString(1),
                TradeDate            = reader.GetDateTime(2),
                ClosingPrice         = (decimal)reader.GetDouble(3),
                AdjustedClosingPrice = (decimal)reader.GetDouble(4),
                FirstPrice           = reader.IsDBNull(5)  ? null : (decimal)reader.GetDouble(5),
                YesterdayPrice       = reader.IsDBNull(6)  ? null : (decimal)reader.GetDouble(6),
                MinPrice             = reader.IsDBNull(7)  ? null : (decimal)reader.GetDouble(7),
                MaxPrice             = reader.IsDBNull(8)  ? null : (decimal)reader.GetDouble(8),
                PriceChange          = reader.IsDBNull(9)  ? null : (decimal)reader.GetDouble(9),
                TotalTrades          = reader.IsDBNull(10) ? null : reader.GetInt64(10),
                TotalVolume          = reader.IsDBNull(11) ? null : reader.GetInt64(11),
                TotalValue           = reader.IsDBNull(12) ? null : (decimal)reader.GetDouble(12),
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
        cmd.Parameters.Add(
            new DuckDBParameter { ParameterName = "code", Value = instrumentCode });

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
            cmd.Parameters.Add(
                new DuckDBParameter { ParameterName = "code", Value = instrumentCode });

            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            _writeLock.Release();
        }
    }
}