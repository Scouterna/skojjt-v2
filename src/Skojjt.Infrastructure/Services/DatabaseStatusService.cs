using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Skojjt.Infrastructure.Data;

namespace Skojjt.Infrastructure.Services;

/// <summary>
/// Database connection info, migration status and table row counts.
/// A null row count means the table could not be counted (e.g. timeout).
/// </summary>
public record DatabaseStatus(
    bool CanConnect,
    string? Database,
    string? DataSource,
    string? ServerVersion,
    IReadOnlyList<string> AppliedMigrations,
    IReadOnlyList<string> PendingMigrations,
    IReadOnlyDictionary<string, long?> TableRowCounts);

/// <summary>
/// Reads database status for the admin UI and the admin stats API.
/// </summary>
public class DatabaseStatusService
{
    private readonly IDbContextFactory<SkojjtDbContext> _contextFactory;
    private readonly ILogger<DatabaseStatusService> _logger;

    public DatabaseStatusService(
        IDbContextFactory<SkojjtDbContext> contextFactory,
        ILogger<DatabaseStatusService> logger)
    {
        _contextFactory = contextFactory;
        _logger = logger;
    }

    public async Task<DatabaseStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

        if (!await context.Database.CanConnectAsync(cancellationToken))
            return new DatabaseStatus(false, null, null, null, [], [], new Dictionary<string, long?>());

        var connection = context.Database.GetDbConnection();
        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        var pendingMigrations = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();

        // Table row counts using actual COUNT(*) — pg_stat estimates
        // (n_live_tup) are stale after migrations or bulk imports
        var tables = new Dictionary<string, long?>();
        string? serverVersion;
        await connection.OpenAsync(cancellationToken);
        try
        {
            serverVersion = connection.ServerVersion;

            // Get table names from system catalog
            var tableNames = new List<(string Schema, string Name)>();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = "SELECT schemaname, relname FROM pg_stat_user_tables";
                using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    tableNames.Add((reader.GetString(0), reader.GetString(1)));
                }
            }

            // Count each table. A failure (timeout, missing permission) only affects
            // that table and is reported as null, so one slow table doesn't fail the rest.
            foreach (var (schema, name) in tableNames)
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM {QuoteIdentifier(schema)}.{QuoteIdentifier(name)}";
                try
                {
                    tables[$"{schema}.{name}"] = (long)(await cmd.ExecuteScalarAsync(cancellationToken))!;
                }
                catch (DbException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Could not count rows in {Schema}.{Table}", schema, name);
                    tables[$"{schema}.{name}"] = null;
                }
            }
        }
        finally
        {
            await connection.CloseAsync();
        }

        return new DatabaseStatus(
            true,
            connection.Database,
            connection.DataSource,
            serverVersion,
            appliedMigrations,
            pendingMigrations,
            tables);
    }

    /// <summary>
    /// Quotes a PostgreSQL identifier, escaping embedded double quotes.
    /// </summary>
    private static string QuoteIdentifier(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"")}\"";
}
