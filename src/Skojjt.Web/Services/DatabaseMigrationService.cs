using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Skojjt.Infrastructure.Data;

namespace Skojjt.Web.Services;

/// <summary>
/// Applies pending EF Core migrations in the background after the web server has started.
/// Running migrations before app.Run() kept Kestrel from listening until the database was
/// reachable, which on Azure App Service (VNet + private Postgres) could exceed the 230s
/// container start limit and get the container killed and restarted. /healthz reports
/// Unhealthy (via <see cref="DatabaseMigrationHealthCheck"/>) until migrations complete, so
/// the deploy workflow and the slot-swap warmup wait for them before routing traffic here.
/// </summary>
public class DatabaseMigrationService : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly IDbContextFactory<SkojjtDbContext> _dbFactory;
    private readonly ILogger<DatabaseMigrationService> _logger;
    private volatile bool _isCompleted;

    public DatabaseMigrationService(IDbContextFactory<SkojjtDbContext> dbFactory, ILogger<DatabaseMigrationService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    public bool IsCompleted => _isCompleted;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Make sure host startup (and Kestrel) never waits on the synchronous part of MigrateAsync.
        await Task.Yield();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var db = await _dbFactory.CreateDbContextAsync(stoppingToken);
                _logger.LogInformation("Applying pending database migrations...");
                await db.Database.MigrateAsync(stoppingToken);
                _logger.LogInformation("Database migrations applied successfully.");
                _isCompleted = true;
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to apply database migrations. Retrying in {Delay}.", RetryDelay);
            }

            await Task.Delay(RetryDelay, stoppingToken);
        }
    }
}

/// <summary>
/// Reports Unhealthy until <see cref="DatabaseMigrationService"/> has applied all migrations.
/// </summary>
public class DatabaseMigrationHealthCheck : IHealthCheck
{
    private readonly DatabaseMigrationService _migrations;

    public DatabaseMigrationHealthCheck(DatabaseMigrationService migrations)
    {
        _migrations = migrations;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_migrations.IsCompleted
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database migrations have not completed yet."));
    }
}
