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


    public async Task UpsertPricesAsync(
    long symbolId,
    string instrumentCode,
    IEnumerable<DailyClosingPrice> prices,
    CancellationToken ct = default)
    {
        var list = prices as IList<DailyClosingPrice> ?? prices.ToList();
        if (list.Count == 0) return;

        // DuckDB is single-writer. Serialize write operations to avoid
        // "database is locked" errors when multiple requests arrive
        // concurrently (e.g., user clicks Batch Sync twice).
        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = _db.CreateConnection();

            // =================================================================
            // Wrap the entire operation in a single transaction.
            // Without this, each INSERT commits on its own, which is
            // extremely slow for DuckDB (the transaction overhead per row
            // dominates). With one transaction, we get near-bulk-insert
            // performance even though we still execute row-by-row.
            // =================================================================
            await using var transaction = await conn.BeginTransactionAsync(ct);

            var sw = System.Diagnostics.Stopwatch.StartNew();

            // ---- Step 1: delete existing rows for this symbol ----
            await using (var del = conn.CreateCommand())
            {
                del.Transaction = transaction;
                del.CommandText =
                    "DELETE FROM daily_closing_prices WHERE symbol_id = $sid";
                del.Parameters.Add(new DuckDBParameter("sid", symbolId));
                await del.ExecuteNonQueryAsync(ct);
            }

            // ---- Step 2: insert new rows using a prepared statement ----
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = transaction;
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

            // Build parameter objects once and reuse them across all rows.
            // Names are given WITHOUT the leading '$'.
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

            // ---- Step 3: loop and insert ----
            foreach (var p in list)
            {
                ct.ThrowIfCancellationRequested();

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

                await cmd.ExecuteNonQueryAsync(ct);
            }

            // ---- Step 4: commit ----
            // A single commit at the end is what makes this fast.
            await transaction.CommitAsync(ct);

            sw.Stop();

            _logger.LogInformation(
                "Upserted {Count} prices for {Code} (ID={Id}) in {Ms} ms",
                list.Count, instrumentCode, symbolId, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            // The transaction is disposed automatically on exception,
            // which rolls back. We just log the failure here.
            _logger.LogError(ex,
                "Failed to upsert prices for {Code} (ID={Id})",
                instrumentCode, symbolId);
            throw;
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
                SymbolId = reader.GetInt64(0),
                InstrumentCode = reader.GetString(1),
                TradeDate = reader.GetDateTime(2),
                ClosingPrice = (decimal)reader.GetDouble(3),
                AdjustedClosingPrice = (decimal)reader.GetDouble(4),
                FirstPrice = reader.IsDBNull(5) ? null : (decimal)reader.GetDouble(5),
                YesterdayPrice = reader.IsDBNull(6) ? null : (decimal)reader.GetDouble(6),
                MinPrice = reader.IsDBNull(7) ? null : (decimal)reader.GetDouble(7),
                MaxPrice = reader.IsDBNull(8) ? null : (decimal)reader.GetDouble(8),
                PriceChange = reader.IsDBNull(9) ? null : (decimal)reader.GetDouble(9),
                TotalTrades = reader.IsDBNull(10) ? null : reader.GetInt64(10),
                TotalVolume = reader.IsDBNull(11) ? null : reader.GetInt64(11),
                TotalValue = reader.IsDBNull(12) ? null : (decimal)reader.GetDouble(12),
            });
        }

        return result;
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

            // ---- DELETE existing ----
            await using (var del = conn.CreateCommand())
            {
                del.Transaction = transaction;
                del.CommandText =
                    "DELETE FROM daily_closing_prices WHERE symbol_id = $sid";
                del.Parameters.Add(new DuckDBParameter("sid", symbolId));
                await del.ExecuteNonQueryAsync(ct);
            }

            // ---- INSERT all ----
            await InsertRowsAsync(conn, transaction, symbolId, instrumentCode, list, ct);

            await transaction.CommitAsync(ct);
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

            await InsertRowsAsync(conn, transaction, symbolId, instrumentCode, list, ct);

            await transaction.CommitAsync(ct);

            return list.Count;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    // ========================================================================
    // Shared insert logic
    // ========================================================================
    private async Task InsertRowsAsync(
        DuckDBConnection conn,
        System.Data.Common.DbTransaction transaction,
        long symbolId,
        string instrumentCode,
        IList<DailyClosingPrice> list,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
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
            ct.ThrowIfCancellationRequested();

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

            await cmd.ExecuteNonQueryAsync(ct);
        }

        _logger.LogInformation(
            "Inserted {Count} rows for {Code} (ID={Id})",
            list.Count, instrumentCode, symbolId);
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