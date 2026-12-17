-- ============================================================================
-- DuckDB schema for market data
-- ============================================================================
-- DuckDB is a column-store, OLAP-oriented database. It supports real DATE
-- and TIMESTAMP types (unlike SQLite) and uses them here for efficient
-- time-range scans during backtesting.
-- ============================================================================

CREATE TABLE daily_closing_prices (
    symbol_id               BIGINT NOT NULL,
    instrument_code         VARCHAR NOT NULL,
    trade_date              DATE NOT NULL,
    closing_price           DOUBLE NOT NULL,
    adjusted_closing_price  DOUBLE NOT NULL,
    fully_adjusted_open     DOUBLE,
    fully_adjusted_high     DOUBLE,
    fully_adjusted_low      DOUBLE,
    fully_adjusted_close    DOUBLE,
    adjustment_factor       DOUBLE DEFAULT 1.0,
    first_price             DOUBLE,
    yesterday_price         DOUBLE,
    min_price               DOUBLE,
    max_price               DOUBLE,
    price_change            DOUBLE,
    total_trades            BIGINT,
    total_volume            BIGINT,
    total_value             DOUBLE,
    PRIMARY KEY (symbol_id, trade_date)
);

-- Index for lookups by instrument code (join with SQLite SYMBOLS or
-- query a single symbol's history).
CREATE INDEX IF NOT EXISTS idx_prices_code_date
    ON daily_closing_prices (instrument_code, trade_date);

-- Index for date-range scans (the most common backtest pattern).
CREATE INDEX IF NOT EXISTS idx_prices_date
    ON daily_closing_prices (trade_date);
