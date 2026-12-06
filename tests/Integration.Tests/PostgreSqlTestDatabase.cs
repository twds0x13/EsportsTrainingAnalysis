using EsportsTraining.Infrastructure.Database;
using Npgsql;
using Xunit.Sdk;

namespace EsportsTraining.Integration.Tests;

internal sealed class PostgreSqlTestDatabase : IAsyncDisposable
{
    private readonly NpgsqlDataSource _admin;
    private readonly string _schemaName;

    private PostgreSqlTestDatabase(NpgsqlDataSource admin, NpgsqlDataSource dataSource, string schemaName, string connectionString)
    {
        _admin = admin;
        DataSource = dataSource;
        ConnectionString = connectionString;
        _schemaName = schemaName;
    }

    public NpgsqlDataSource DataSource { get; }

    public string ConnectionString { get; }

    public static async Task<PostgreSqlTestDatabase> CreateAsync(bool initialize = true)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSQL")
            ?? Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=127.0.0.1;Port=5432;Database=esports_training;Username=esports_dev;Password=local-only-change-me";
        var admin = NpgsqlDataSource.Create(connectionString);
        try
        {
            await using var connection = await admin.OpenConnectionAsync();
        }
        catch (NpgsqlException exception)
        {
            await admin.DisposeAsync();
            throw SkipException.ForSkip($"PostgreSQL is unavailable: {exception.Message}");
        }

        var schema = $"account_test_{Guid.NewGuid():N}";
        await using (var create = admin.CreateCommand($"CREATE SCHEMA {schema};"))
        {
            await create.ExecuteNonQueryAsync();
        }
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schema };
        var database = new PostgreSqlTestDatabase(admin, NpgsqlDataSource.Create(builder.ConnectionString), schema, builder.ConnectionString);
        try
        {
            if (initialize)
            {
                await new DatabaseInitializer(database.DataSource).InitializeAsync(CancellationToken.None);
            }
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var command = DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<long> CountAsync(string table)
    {
        // Callers supply only fixed test-owned table names.
        await using var command = DataSource.CreateCommand($"SELECT count(*) FROM {table};");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    public async ValueTask DisposeAsync()
    {
        await DataSource.DisposeAsync();
        try
        {
            await using var drop = _admin.CreateCommand($"DROP SCHEMA IF EXISTS {_schemaName} CASCADE;");
            await drop.ExecuteNonQueryAsync();
        }
        finally
        {
            await _admin.DisposeAsync();
        }
    }
}
