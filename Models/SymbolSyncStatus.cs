using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StrategyMate.Models;

/// <summary>
/// Tracks the last successful price sync for a symbol.
/// Used to fetch only new rows on subsequent syncs.
/// </summary>
[Table("SYMBOL_SYNC_STATUS")]
public class SymbolSyncStatus
{
    [Key]
    [Column("SYMBOL_ID")]
    public long SymbolId { get; set; }

    /// <summary>
    /// The newest trade date stored in DuckDB for this symbol, in
    /// yyyy-MM-dd format. Null if the symbol has never been synced.
    /// </summary>
    [Column("LAST_SYNCED_DATE")]
    public string? LastSyncedDate { get; set; }

    /// <summary>
    /// When the last sync completed (regardless of whether new rows were added).
    /// </summary>
    [Column("LAST_SYNCED_AT")]
    public DateTime LastSyncedAt { get; set; }

    /// <summary>
    /// Total row count in DuckDB for this symbol at the time of the last sync.
    /// </summary>
    [Column("LAST_RECORD_COUNT")]
    public long? LastRecordCount { get; set; }

    [Column("UPDATED_AT")]
    public DateTime UpdatedAt { get; set; }

    [ForeignKey(nameof(SymbolId))]
    public Symbol? Symbol { get; set; }
}