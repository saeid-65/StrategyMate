namespace StrategyMate.Services;

/// <summary>
/// Holds the current state of a batch sync operation.
/// Registered as a singleton so its state is shared across all
/// Blazor circuits and survives page navigation.
/// </summary>
public class SyncState
{
    // ================= Status =================
    public bool IsRunning { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    // ================= Progress =================
    public int TotalSymbols { get; set; }
    public int ProcessedSymbols { get; set; }
    public int FailedSymbols { get; set; }
    public long TotalRecordsSaved { get; set; }

    // ================= Current item =================
    public string? CurrentSymbolCode { get; set; }
    public string? CurrentSymbolName { get; set; }

    // ================= Messages =================
    public string? StatusMessage { get; set; }
    public string? ErrorMessage { get; set; }

    // ================= Cancellation =================
    public CancellationTokenSource? CancellationTokenSource { get; set; }

    // ================= Failed items =================
    /// <summary>
    /// List of symbols that failed during the current/last run.
    /// Cleared at the start of each run.
    /// </summary>
    public List<FailedSymbol> FailedItems { get; } = new();

    // ================= Derived =================

    /// <summary>Percentage of the batch completed (0–100).</summary>
    public double ProgressPercent =>
        TotalSymbols == 0 ? 0.0 : (double)ProcessedSymbols / TotalSymbols * 100.0;

    /// <summary>Elapsed time since the run started.</summary>
    public TimeSpan? Elapsed =>
        StartedAt is null ? null : (FinishedAt ?? DateTime.Now) - StartedAt.Value;

    // ================= Events =================

    /// <summary>
    /// Raised whenever the state changes. Subscribers (Blazor pages)
    /// should marshal this to the UI thread via InvokeAsync.
    /// </summary>
    public event Action? StateChanged;

    public void NotifyStateChanged() => StateChanged?.Invoke();

    // ================= Lifecycle =================

    /// <summary>
    /// Resets the state to a clean slate before a new run.
    /// </summary>
    public void Reset()
    {
        IsRunning = false;
        StartedAt = null;
        FinishedAt = null;
        TotalSymbols = 0;
        ProcessedSymbols = 0;
        FailedSymbols = 0;
        TotalRecordsSaved = 0;
        CurrentSymbolCode = null;
        CurrentSymbolName = null;
        StatusMessage = null;
        ErrorMessage = null;
        FailedItems.Clear();

        CancellationTokenSource?.Dispose();
        CancellationTokenSource = null;
    }
}

/// <summary>
/// A single symbol that failed during a batch sync.
/// </summary>
public record FailedSymbol(
    string InstrumentCode,
    string? SymbolName,
    string ErrorMessage);