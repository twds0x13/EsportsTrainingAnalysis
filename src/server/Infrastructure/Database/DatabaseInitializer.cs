using Npgsql;
using Microsoft.Extensions.Configuration;
using System.Reflection;
using System.Text.RegularExpressions;

namespace EsportsTraining.Infrastructure.Database;

public sealed class DatabaseInitializer
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly string? _legacyIssuer;

    public DatabaseInitializer(NpgsqlDataSource dataSource, IConfiguration? configuration = null)
    {
        _dataSource = dataSource;
        _legacyIssuer = configuration?["Authentication:LegacyIssuer"];
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var bootstrap = new NpgsqlCommand("""
            SELECT pg_advisory_xact_lock(761942188034);
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                applied_at_utc TIMESTAMPTZ NOT NULL
            );
            """, connection, transaction))
        {
            await bootstrap.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var legacyIssuer = new NpgsqlCommand(
            "SELECT set_config('esports.legacy_identity_issuer', @issuer, true);", connection, transaction))
        {
            legacyIssuer.Parameters.AddWithValue("issuer", _legacyIssuer ?? string.Empty);
            await legacyIssuer.ExecuteNonQueryAsync(cancellationToken);
        }

        var resources = Assembly.GetExecutingAssembly()
            .GetManifestResourceNames()
            .Where(name => name.Contains(".Database.Migrations.", StringComparison.Ordinal) &&
                name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .Select(name =>
            {
                var filename = name.Split(".Database.Migrations.", 2, StringSplitOptions.None)[1];
                var match = Regex.Match(filename, "^(?<version>[0-9]+)_(?<name>.+)\\.sql$");
                if (!match.Success || !int.TryParse(match.Groups["version"].Value, out var version))
                {
                    throw new InvalidOperationException($"Migration resource '{name}' has an invalid filename.");
                }

                return (ResourceName: name, Version: version, Name: match.Groups["name"].Value);
            })
            .GroupBy(item => item.Version)
            .Select(group => group.Count() == 1
                ? group.Single()
                : throw new InvalidOperationException($"Migration version {group.Key} is duplicated."))
            .OrderBy(item => item.Version)
            .ToArray();

        foreach (var migrationInfo in resources)
        {
            await using var check = new NpgsqlCommand(
                "SELECT 1 FROM schema_migrations WHERE version = @version;",
                connection,
                transaction);
            check.Parameters.AddWithValue("version", migrationInfo.Version);
            if (await check.ExecuteScalarAsync(cancellationToken) is not null)
            {
                continue;
            }

            await using var stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(migrationInfo.ResourceName)
                ?? throw new InvalidOperationException(
                    $"Embedded migration '{migrationInfo.ResourceName}' was not found.");
            using var reader = new StreamReader(stream);
            var sql = await reader.ReadToEndAsync(cancellationToken);

            await using (var migration = new NpgsqlCommand(sql, connection, transaction))
            {
                await migration.ExecuteNonQueryAsync(cancellationToken);
            }

            await using var record = new NpgsqlCommand("""
                INSERT INTO schema_migrations (version, name, applied_at_utc)
                VALUES (@version, @name, @applied_at_utc);
                """, connection, transaction);
            record.Parameters.AddWithValue("version", migrationInfo.Version);
            record.Parameters.AddWithValue("name", migrationInfo.Name);
            record.Parameters.AddWithValue("applied_at_utc", DateTimeOffset.UtcNow);
            await record.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
