using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StrategyMate.Data;
using StrategyMate.Models;

namespace StrategyMate.Services;

/// <summary>
/// Orchestrates a batch synchronization of daily closing prices for all
/// active symbols. Runs in the background and reports progress via
/// <see cref="SyncState"/>. Only one batch may run at a time.
///
/// For each symbol, the service:
///   1. Reads the previous sync status from SQLite.
///   2. If never synced → full replace.
///   3. Otherwise → incremental insert (only rows newer than the last
///      synced date).
///   4. Updates the sync status after a successful write.
/// </summary>
public class BatchSyncService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly SyncState _state;
    private readonly ILogger<BatchSyncService> _logger;

    /// <summary>
    /// Delay between consecutive TSETMC requests to stay below the
    /// API's rate limit (approximately 60 requests per minute).
    /// </summary>
    private static readonly TimeSpan DelayBetweenRequests = TimeSpan.FromMilliseconds(1100);

    public BatchSyncService(
        IServiceScopeFactory scopeFactory,
        IDbContextFactory<AppDbContext> dbContextFactory,
        SyncState state,
        ILogger<BatchSyncService> logger)
    {
        _scopeFactory = scopeFactory;
        _dbContextFactory = dbContextFactory;
        _state = state;
        _logger = logger;
    }

    // ========================================================================
    // Public API
    // ========================================================================

    /// <summary>
    /// Starts a batch sync in the background. Returns immediately;
    /// progress is reported via <see cref="SyncState"/>.
    /// </summary>
    public void Start()
    {
        if (_state.IsRunning)
        {
            _logger.LogWarning("Batch sync is already running; ignoring Start().");
            return;
        }

        _state.Reset();
        _state.IsRunning = true;
        _state.StartedAt = DateTime.Now;
        _state.StatusMessage = "Starting batch sync...";
        _state.CancellationTokenSource = new CancellationTokenSource();
        _state.NotifyStateChanged();

        var token = _state.CancellationTokenSource.Token;

        // Fire-and-forget: exceptions are handled inside RunAsync.
        _ = Task.Run(() => RunAsync(token), CancellationToken.None);
    }

    /// <summary>
    /// Requests cancellation of the running batch sync.
    /// </summary>
    public void Cancel()
    {
        if (!_state.IsRunning) return;

        _state.CancellationTokenSource?.Cancel();
        _state.StatusMessage = "Cancellation requested...";
        _state.NotifyStateChanged();
    }

    // ========================================================================
    // Background worker
    // ========================================================================

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            // Resolve scoped services in a fresh scope (typed HttpClient,
            // MarketDataService, SyncStatusService, etc.).
            using var scope = _scopeFactory.CreateScope();
            var tsetmc = scope.ServiceProvider.GetRequiredService<ITsetmcService>();
            var marketData = scope.ServiceProvider.GetRequiredService<IMarketDataService>();
            var syncStatus = scope.ServiceProvider.GetRequiredService<ISyncStatusService>();

            // ---- 1. Load active symbols from SQLite ----
            List<Symbol> symbols;
            await using (var db = await _dbContextFactory.CreateDbContextAsync(ct))
            {
                symbols = await db.Symbols
                    .AsNoTracking()
                    .Where(s => s.IsActive == 1)
                    .OrderBy(s => s.SymbolName)
                    .ToListAsync(ct);
            }

            _state.TotalSymbols = symbols.Count;
            _state.NotifyStateChanged();

            _logger.LogInformation(
                "Batch sync started for {Count} active symbols.", symbols.Count);

            // ---- 2. Process each symbol sequentially ----
            foreach (var symbol in symbols)
            {
                ct.ThrowIfCancellationRequested();

                _state.CurrentSymbolCode = symbol.InstrumentCode;
                _state.CurrentSymbolName = symbol.SymbolName;
                _state.StatusMessage = $"Fetching {symbol.SymbolName}...";
                _state.NotifyStateChanged();

                try
                {
                    // ---- 2a. Look up the previous sync status ----
                    var existingStatus = await syncStatus.GetAsync(symbol.Id);
                    var lastSyncedDate = existingStatus?.LastSyncedDate;

                    // ---- 2b. Fetch the latest data from TSETMC ----
                    var prices = await tsetmc.GetClosingPricesAsync(symbol.InstrumentCode);

                    if (prices is not { Count: > 0 })
                    {
                        _logger.LogWarning(
                            "No data returned for {Code} ({Name}).",
                            symbol.InstrumentCode, symbol.SymbolName);

                        // Still mark as processed, but don't update sync status.
                        _state.ProcessedSymbols++;
                        _state.NotifyStateChanged();
                        continue;
                    }

                    // Fill in SymbolId (DuckDB FK to SQLite SYMBOLS.ID).
                    foreach (var p in prices)
                    {
                        p.SymbolId = symbol.Id;
                    }

                    // ---- 2c. Decide mode: full or incremental ----
                    int insertedCount;
                    bool usedIncremental;

                    if (lastSyncedDate is null)
                    {
                        // First time → full replace.
                        _state.StatusMessage =
                            $"Full sync for {symbol.SymbolName}...";
                        _state.NotifyStateChanged();

                        await marketData.FullReplaceAsync(
                            symbol.Id, symbol.InstrumentCode, prices, ct);

                        insertedCount = prices.Count;
                        usedIncremental = false;
                    }
                    else
                    {
                        // Incremental sync.
                        var since = DateTime.ParseExact(
                            lastSyncedDate,
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture);

                        _state.StatusMessage =
                            $"Incremental sync for {symbol.SymbolName} " +
                            $"(newer than {since:yyyy-MM-dd})...";
                        _state.NotifyStateChanged();

                        insertedCount = await marketData.IncrementalSyncAsync(
                            symbol.Id, symbol.InstrumentCode, prices, since, ct);

                        usedIncremental = true;
                    }

                    // ---- 2d. Update the sync status in SQLite ----
                    var newestDate = prices.Max(p => p.TradeDate.Date);
                    var storedCount = await marketData.CountAsync(symbol.InstrumentCode);

                    await syncStatus.UpdateAsync(
                        symbol.Id,
                        newestDate.ToString("yyyy-MM-dd"),
                        storedCount);

                    _state.TotalRecordsSaved += insertedCount;

                    _logger.LogInformation(
                        "{Mode} sync for {Code}: fetched={Fetched}, inserted={Inserted}",
                        usedIncremental ? "Incremental" : "Full",
                        symbol.InstrumentCode, prices.Count, insertedCount);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // User clicked Cancel — propagate to the outer catch.
                    throw;
                }
                catch (TaskCanceledException ex)
                {
                    // HTTP timeout. Treat as a per-symbol failure and continue.
                    _state.FailedSymbols++;
                    _state.FailedItems.Add(new FailedSymbol(
                        symbol.InstrumentCode,
                        symbol.SymbolName,
                        "HTTP timeout"));

                    _logger.LogWarning(ex,
                        "Timeout fetching {Code} ({Name}); skipping.",
                        symbol.InstrumentCode, symbol.SymbolName);
                }
                catch (Exception ex)
                {
                    // Any other error — per-symbol failure, continue.
                    _state.FailedSymbols++;
                    _state.FailedItems.Add(new FailedSymbol(
                        symbol.InstrumentCode,
                        symbol.SymbolName,
                        ex.Message));

                    _logger.LogError(ex,
                        "Failed to sync {Code} ({Name}).",
                        symbol.InstrumentCode, symbol.SymbolName);
                }

                _state.ProcessedSymbols++;
                _state.NotifyStateChanged();

                // Throttle between requests.
                if (_state.ProcessedSymbols < _state.TotalSymbols)
                {
                    await Task.Delay(DelayBetweenRequests, ct);
                }
            }

            _state.StatusMessage = "Batch sync completed.";
        }
        catch (OperationCanceledException)
        {
            _state.StatusMessage = "Cancelled by user.";
            _logger.LogWarning("Batch sync was cancelled by user.");
        }
        catch (Exception ex)
        {
            _state.ErrorMessage = ex.Message;
            _state.StatusMessage = "Batch sync failed.";
            _logger.LogError(ex, "Unexpected error during batch sync.");
        }
        finally
        {
            _state.IsRunning = false;
            _state.FinishedAt = DateTime.Now;
            _state.CurrentSymbolCode = null;
            _state.CurrentSymbolName = null;
            _state.NotifyStateChanged();
        }
    }
}