using Microsoft.EntityFrameworkCore;
using StrategyMate.Data;
using StrategyMate.Models;

namespace StrategyMate.Services;

public class SyncStatusService : ISyncStatusService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    public SyncStatusService(IDbContextFactory<AppDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<string?> GetLastSyncedDateAsync(long symbolId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.SymbolSyncStatuses
            .AsNoTracking()
            .Where(s => s.SymbolId == symbolId)
            .Select(s => s.LastSyncedDate)
            .FirstOrDefaultAsync();
    }

    public async Task<SymbolSyncStatusDto?> GetAsync(long symbolId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var row = await db.SymbolSyncStatuses
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.SymbolId == symbolId);

        return row is null
            ? null
            : new SymbolSyncStatusDto(
                row.SymbolId,
                row.LastSyncedDate,
                row.LastSyncedAt,
                row.LastRecordCount);
    }

    public async Task UpdateAsync(long symbolId, string lastSyncedDate, long recordCount)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        var existing = await db.SymbolSyncStatuses
            .FirstOrDefaultAsync(s => s.SymbolId == symbolId);

        if (existing is null)
        {
            db.SymbolSyncStatuses.Add(new SymbolSyncStatus
            {
                SymbolId = symbolId,
                LastSyncedDate = lastSyncedDate,
                LastSyncedAt = DateTime.UtcNow,
                LastRecordCount = recordCount,
                UpdatedAt = DateTime.UtcNow,
            });
        }
        else
        {
            existing.LastSyncedDate = lastSyncedDate;
            existing.LastSyncedAt = DateTime.UtcNow;
            existing.LastRecordCount = recordCount;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
    }
}