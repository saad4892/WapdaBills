using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace WapdaBill.Services;

/// <summary>Ensures the target SQL Server database exists before EF MigrateAsync.</summary>
public static class SqlServerBootstrap
{
    public static string WithShortTimeout(string connectionString, int seconds = 15)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            ConnectTimeout = seconds
        };
        return builder.ConnectionString;
    }

    /// <summary>
    /// Returns a usable connection string. Tries the configured database first;
    /// if CREATE DATABASE is denied and the DB is missing, falls back to <paramref name="fallbackDatabase"/>.
    /// Returns null if SQL Server is unreachable (caller may fall back to SQLite).
    /// </summary>
    public static async Task<string?> TryResolveConnectionStringAsync(
        string connectionString,
        string? fallbackDatabase,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        connectionString = WithShortTimeout(connectionString);
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        if (string.IsNullOrWhiteSpace(database))
        {
            logger?.LogError("Connection string must include Database / Initial Catalog.");
            return null;
        }

        try
        {
            if (await CanOpenAsync(connectionString, cancellationToken))
            {
                logger?.LogInformation("Connected to SQL Server database {Database}.", database);
                return connectionString;
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "SQL probe failed for {Database}.", database);
        }

        // Try create on master (only if master itself is reachable).
        try
        {
            var masterBuilder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };
            await using var connection = new SqlConnection(masterBuilder.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                IF DB_ID(@name) IS NULL
                BEGIN
                    DECLARE @sql nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(@name);
                    EXEC(@sql);
                END
                """;
            command.Parameters.AddWithValue("@name", database);
            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
                logger?.LogInformation("Created SQL Server database {Database}.", database);
            }
            catch (SqlException ex) when (ex.Number is 262 or 229)
            {
                logger?.LogWarning(
                    ex,
                    "CREATE DATABASE denied for {Database}. Will try fallback database if configured.",
                    database);
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(
                ex,
                "Cannot reach SQL Server host (master). Live hosting often blocks outbound SQL ports. Error: {Message}",
                ex.Message);
            return null;
        }

        if (await CanOpenAsync(connectionString, cancellationToken))
        {
            return connectionString;
        }

        if (!string.IsNullOrWhiteSpace(fallbackDatabase)
            && !string.Equals(fallbackDatabase, database, StringComparison.OrdinalIgnoreCase))
        {
            var fallbackCs = new SqlConnectionStringBuilder(connectionString)
            {
                InitialCatalog = fallbackDatabase
            }.ConnectionString;

            if (await CanOpenAsync(fallbackCs, cancellationToken))
            {
                logger?.LogWarning(
                    "Using fallback SQL database {Fallback} (schema wapdabill). Preferred DB {Preferred} was unavailable.",
                    fallbackDatabase,
                    database);
                return fallbackCs;
            }
        }

        logger?.LogError(
            "Cannot open SQL database '{Database}'. Host may block outbound TCP 1433 to the SQL server.",
            database);
        return null;
    }

    private static async Task<bool> CanOpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var probe = new SqlConnection(WithShortTimeout(connectionString));
            await probe.OpenAsync(cancellationToken);
            return true;
        }
        catch (SqlException ex)
        {
            // Network/firewall/login failures all return false so caller can fall back.
            System.Diagnostics.Debug.WriteLine(ex.Message);
            return false;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public static bool IsSqlServer(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        if (connectionString.Contains(".db", StringComparison.OrdinalIgnoreCase)
            && !connectionString.Contains("Server=", StringComparison.OrdinalIgnoreCase)
            && !connectionString.Contains("User Id=", StringComparison.OrdinalIgnoreCase)
            && !connectionString.Contains("User ID=", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return connectionString.Contains("Server=", StringComparison.OrdinalIgnoreCase)
               || connectionString.Contains("Initial Catalog=", StringComparison.OrdinalIgnoreCase)
               || connectionString.Contains("Database=", StringComparison.OrdinalIgnoreCase);
    }
}
