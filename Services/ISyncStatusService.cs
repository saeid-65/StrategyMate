namespace StrategyMate.Services;

/// <summary>
/// Reads and writes per-symbol sync status in SQLite.
/// </summary>
public interface ISyncStatusService
{
    /// <summary>
    /// Returns the last synced date for a symbol, or null if never synced.
    /// </summary>
    Task<string?> GetLastSyncedDateAsync(long symbolId);

    /// <summary>
    /// Returns the full status record for a symbol, or null.
    /// </summary>
    Task<SymbolSyncStatusDto?> GetAsync(long symbolId);

    /// <summary>
    /// Inserts or updates the status after a successful sync.
    /// </summary>
    Task UpdateAsync(long symbolId, string lastSyncedDate, long recordCount);
}

/// <summary>
/// DTO for reading sync status in the UI.
/// </summary>
public record SymbolSyncStatusDto(
    long SymbolId,
    string? LastSyncedDate,
    DateTime LastSyncedAt,
    long? LastRecordCount);