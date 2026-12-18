using Microsoft.EntityFrameworkCore;
using StrategyMate.Components;
using StrategyMate.Data;
using StrategyMate.Services;
using StrategyMate.Services.Strategies;
using StrategyMate.Services.Backtest;
using ApexCharts;

var builder = WebApplication.CreateBuilder(args);

// ========================================================================
// Blazor services
// ========================================================================
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ========================================================================
// SQLite database (reference data + sync status)
// ========================================================================
// The SQLite file and its schema are managed manually by the developer.
// See Data/sqlite-schema.sql.
//
// In Development the database lives inside the project folder under
// Data/Databases/ so it sits next to the schema script. ContentRootPath
// points at the project folder, NOT bin/, so `dotnet clean` / `dotnet
// build` will never touch it.
//
// In Production we move it to a stable per-user location so that
// re-publishing or relocating the app folder cannot destroy user data.
string sqlitePath;

if (builder.Environment.IsDevelopment())
{
    // {ProjectRoot}/Data/Databases/strategy-mate.db
    sqlitePath = Path.Combine(
        builder.Environment.ContentRootPath,
        "Data",
        "Databases",
        "strategy-mate.db");
}
else
{
    // Linux:   ~/.local/share/StrategyMate/strategy-mate.db
    // Windows: %APPDATA%\StrategyMate\strategy-mate.db
    // macOS:   ~/Library/Application Support/StrategyMate/strategy-mate.db
    var appData = Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData);

    var dataDir = Path.Combine(appData, "StrategyMate");
    Directory.CreateDirectory(dataDir);

    sqlitePath = Path.Combine(dataDir, "strategy-mate.db");
}

// Ensure the parent directory exists (relevant for the dev path).
Directory.CreateDirectory(Path.GetDirectoryName(sqlitePath)!);

// A DbContextFactory (not a scoped DbContext) is registered so that
// multiple Blazor circuits can safely create their own short-lived
// contexts concurrently.
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlite($"Data Source={sqlitePath};Foreign Keys=True"));

// ========================================================================
// DuckDB database (market data: daily closing prices)
// ========================================================================
// The DuckDB file and its schema are managed manually by the developer.
// See Data/duckdb-schema.sql.
string duckPath;

if (builder.Environment.IsDevelopment())
{
    // {ProjectRoot}/Data/Databases/market.duckdb
    duckPath = Path.Combine(
        builder.Environment.ContentRootPath,
        "Data",
        "Databases",
        "market.duckdb");
}
else
{
    var appData = Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData);
    var dataDir = Path.Combine(appData, "StrategyMate");
    Directory.CreateDirectory(dataDir);
    duckPath = Path.Combine(dataDir, "market.duckdb");
}

// MarketDbContext is stateless (just holds the connection string) and
// cheap to construct, so a singleton is appropriate.
builder.Services.AddSingleton(new MarketDbContext(duckPath));

// ========================================================================
// TSETMC HTTP client
// ========================================================================
// Typed HttpClient for the TSETMC public API. The client is configured
// once here so callers don't need to manage User-Agent or timeouts.
//
// The timeout is 90 seconds because the API occasionally takes a long
// time to return symbols with very long histories.
builder.Services.AddHttpClient<ITsetmcService, TsetmcService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(90);

    // The TSETMC API rejects requests without a browser-like User-Agent.
    client.DefaultRequestHeaders.Add("User-Agent",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

    // The API returns JSON for all endpoints we consume.
    client.DefaultRequestHeaders.Add("Accept", "application/json");
});

// ========================================================================
// Application services
// ========================================================================
// Read-only access to the SQLite reference data tables.
builder.Services.AddScoped<ISymbolService, SymbolService>();

// Read/write access to the DuckDB market data.
builder.Services.AddScoped<IMarketDataService, MarketDataService>();

// Per-symbol sync status (in SQLite).
builder.Services.AddScoped<ISyncStatusService, SyncStatusService>();

builder.Services.AddApexCharts();

builder.Services.AddScoped<IIndicatorService, IndicatorService>();

builder.Services.AddScoped<IBacktestEngine, BacktestEngine>();

// Strategies are transient because they hold no state and may be
// created with different parameters per backtest.
builder.Services.AddTransient<RsiCrossoverStrategy>();

// Price adjustment service (fetches TSETMC corporate actions).
builder.Services.AddHttpClient<IPriceAdjustmentService, PriceAdjustmentService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
    client.DefaultRequestHeaders.Add("User-Agent",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
    client.DefaultRequestHeaders.Add("Accept", "application/json");
});

// ========================================================================
// Batch sync (singletons — shared across the whole application)
// ========================================================================
builder.Services.AddSingleton<SyncState>();
builder.Services.AddSingleton<BatchSyncService>();

// ========================================================================
// Build the application
// ========================================================================
var app = builder.Build();

// ========================================================================
// HTTP request pipeline
// ========================================================================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseAntiforgery();

// Serve static assets (CSS, JS, images) from wwwroot.
app.MapStaticAssets();

// Map the Blazor root component and enable interactive Server rendering.
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();