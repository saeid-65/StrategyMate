using DuckDB.NET.Data;

namespace StrategyMate.Data;

/// <summary>
/// Lightweight wrapper around a DuckDB connection.
/// DuckDB is an OLAP-oriented, column-store database — well suited for
/// time-series analytics (backtesting) but with a single-writer model.
///
/// Schema management is intentionally NOT handled here. The schema is
/// created and maintained manually by the developer (via the DuckDB CLI
/// or a GUI tool) using the script in Data/duckdb-schema.sql. This keeps
/// the runtime code simple and puts the developer in full control of
/// when and how the schema changes.
/// </summary>
public class MarketDbContext
{
    private readonly string _connectionString;

    public MarketDbContext(string databasePath)
    {
        _connectionString = $"Data Source={databasePath}";
    }

    /// <summary>
    /// Creates a new open connection. Caller is responsible for disposal.
    /// DuckDB connections are not thread-safe, so each caller should open
    /// its own connection.
    /// </summary>
    public DuckDBConnection CreateConnection()
    {
        var connection = new DuckDBConnection(_connectionString);
        connection.Open();
        return connection;
    }
}