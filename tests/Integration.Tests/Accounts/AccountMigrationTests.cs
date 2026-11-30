using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Accounts;
using EsportsTraining.Domain.Training;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Infrastructure.Database;
using EsportsTraining.Infrastructure.Training;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace EsportsTraining.Integration.Tests.Accounts;

public sealed class AccountMigrationTests
{
    private const string LegacySubject = "legacy-user";
    private const string LegacyIssuer = "https://original.example/realm";

    [Fact]
    public async Task Missing_legacy_issuer_rolls_back_schema_and_preserves_existing_data()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync(initialize: false);
        await InitializeLegacySchema(database);
        var session = await SeedLegacySession(database, completed: false);
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            new DatabaseInitializer(database.DataSource).InitializeAsync(CancellationToken.None));
        Assert.Contains("Authentication:LegacyIssuer", exception.MessageText);
        await using var command = database.DataSource.CreateCommand("""
            SELECT owner_id, (SELECT max(version) FROM schema_migrations), to_regclass('accounts')::text
            FROM training_sessions;
            """);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));
        Assert.Equal(LegacySubject, reader.GetString(0));
        Assert.Equal(2, reader.GetInt32(1));
        Assert.True(reader.IsDBNull(2));
        Assert.Equal(1, await database.CountAsync("session_connectivity_events"));
    }

    [Fact]
    public async Task Legacy_ownership_logs_and_completed_history_survive_and_original_requests_still_replay()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync(initialize: false);
        await InitializeLegacySchema(database);
        var unfinished = await SeedLegacySession(database, completed: false);
        var completed = await SeedLegacySession(database, completed: true);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:LegacyIssuer"] = LegacyIssuer
        }).Build();
        var initializer = new DatabaseInitializer(database.DataSource, configuration);
        await initializer.InitializeAsync(CancellationToken.None);
        await initializer.InitializeAsync(CancellationToken.None);
        Assert.Equal(1, await database.CountAsync("accounts"));
        Assert.Equal(1, await database.CountAsync("external_identities"));
        Assert.Equal(2, await database.CountAsync("session_connectivity_events"));
        var account = await new PostgreSqlAccountRepository(database.DataSource).ResolveAsync(
            new ExternalIdentity(LegacyIssuer, LegacySubject), CancellationToken.None);
        var repository = new PostgreSqlTrainingSessionRepository(database.DataSource);
        foreach (var original in new[] { unfinished, completed })
        {
            var recreated = TrainingSession.Create(original.Session.Id, account.AccountId, original.Session.ExerciseType,
                original.Session.EndCondition, original.Session.ConfigurationVersion,
                original.Session.ConfigurationSnapshotJson, true, original.Session.CreatedAtUtc);
            var replay = await repository.CreateAsync(recreated,
                TrainingSessionService.ComputeCreateFingerprint(recreated), CancellationToken.None);
            Assert.Equal(CreateSessionStatus.Replayed, replay.Status);
            var changed = TrainingSession.Create(original.Session.Id, account.AccountId, original.Session.ExerciseType,
                EndCondition.TargetCount(21), original.Session.ConfigurationVersion, "{}", true, original.Session.CreatedAtUtc);
            Assert.Equal(CreateSessionStatus.Conflict, (await repository.CreateAsync(changed,
                TrainingSessionService.ComputeCreateFingerprint(changed), CancellationToken.None)).Status);
            Assert.Null(await repository.GetByIdAsync(original.Session.Id, Guid.NewGuid(), CancellationToken.None));
        }
        var resultReplay = await repository.CompleteAsync(completed.Session.Id, account.AccountId, completed.Result, true,
            TrainingSessionService.ComputeResultFingerprint(completed.Session.Id, account.AccountId, completed.Result, true),
            completed.Session.CreatedAtUtc.AddDays(31), CancellationToken.None);
        Assert.Equal(CompleteSessionStatus.Replayed, resultReplay.Status);
        var changedResult = new TrainingResult(completed.Result.StartedAtUtc, completed.Result.EndedAtUtc,
            new TrainingMetrics(21, 0, 50000), false);
        Assert.Equal(CompleteSessionStatus.Conflict, (await repository.CompleteAsync(
            completed.Session.Id, account.AccountId, changedResult, true,
            TrainingSessionService.ComputeResultFingerprint(completed.Session.Id, account.AccountId, changedResult, true),
            DateTimeOffset.UtcNow, CancellationToken.None)).Status);
        var history = await repository.GetHistoryAsync(account.AccountId, null, null, 50, null, null, CancellationToken.None);
        Assert.Equal(completed.Session.Id, Assert.Single(history).SessionId);
        var finished = await repository.CompleteAsync(unfinished.Session.Id, account.AccountId, unfinished.Result, true,
            TrainingSessionService.ComputeResultFingerprint(unfinished.Session.Id, account.AccountId, unfinished.Result, true),
            unfinished.Session.CreatedAtUtc.AddSeconds(62), CancellationToken.None);
        Assert.Equal(CompleteSessionStatus.Completed, finished.Status);
    }

    private static async Task InitializeLegacySchema(PostgreSqlTestDatabase database)
    {
        var assembly = typeof(DatabaseInitializer).Assembly;
        foreach (var prefix in new[] { "001_", "002_" })
        {
            var resource = assembly.GetManifestResourceNames().Single(name => name.Contains($".Migrations.{prefix}", StringComparison.Ordinal));
            await using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            await database.ExecuteAsync(await reader.ReadToEndAsync());
        }
        await database.ExecuteAsync("""
            CREATE TABLE schema_migrations (version INTEGER PRIMARY KEY, name TEXT NOT NULL, applied_at_utc TIMESTAMPTZ NOT NULL);
            INSERT INTO schema_migrations VALUES (1, 'initial_schema', now()), (2, 'add_session_constraints', now());
            """);
    }

    private static async Task<(TrainingSession Session, TrainingResult Result)> SeedLegacySession(
        PostgreSqlTestDatabase database, bool completed)
    {
        var now = DateTimeOffset.UtcNow.AddMinutes(-3);
        var created = new DateTimeOffset(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var session = TrainingSession.Create(Guid.NewGuid(), Guid.NewGuid(), ExerciseType.FixedTarget,
            EndCondition.TargetCount(20), "fixed-v1", "{}", true, created);
        var result = new TrainingResult(created.AddSeconds(1), created.AddSeconds(61), new TrainingMetrics(20, 0, 50000), false);
        await using var command = database.DataSource.CreateCommand("""
            INSERT INTO training_sessions (
                session_id, owner_id, exercise_type, end_condition_type, end_condition_value,
                configuration_version, configuration_snapshot_json, is_standard_configuration,
                lifecycle, created_at_utc, expires_at_utc, sync_status, create_fingerprint)
            VALUES (@id, @owner, 1, 2, 20, 'fixed-v1', '{}', true, 1, @created, @expires, 1, @create_fingerprint);
            INSERT INTO session_connectivity_events (session_id, event_id, sequence_number, state, elapsed_since_start_ms, observed_at_utc)
            VALUES (@id, @event_id, 0, 1, 0, @created);
            """);
        command.Parameters.AddWithValue("id", session.Id);
        command.Parameters.AddWithValue("owner", LegacySubject);
        command.Parameters.AddWithValue("created", created);
        command.Parameters.AddWithValue("expires", created.AddDays(30));
        command.Parameters.AddWithValue("create_fingerprint", TrainingSessionService.ComputeCreateFingerprint(session, LegacySubject));
        command.Parameters.AddWithValue("event_id", Guid.NewGuid());
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        if (completed)
        {
            await using var update = database.DataSource.CreateCommand("""
                UPDATE training_sessions SET lifecycle = 2, started_at_utc = @started, ended_at_utc = @ended,
                    result_submitted_at_utc = @submitted, active_duration_ms = 50000,
                    result_validity = 1, ranking_scope = 1, sync_status = 3, connectivity_log_complete = true,
                    valid_click_count = 20, invalid_click_count = 0, exercise_metrics_json = '{}',
                    result_fingerprint = @fingerprint WHERE session_id = @id;
                """);
            update.Parameters.AddWithValue("id", session.Id);
            update.Parameters.AddWithValue("started", result.StartedAtUtc);
            update.Parameters.AddWithValue("ended", result.EndedAtUtc);
            update.Parameters.AddWithValue("submitted", created.AddSeconds(62));
            update.Parameters.AddWithValue("fingerprint", TrainingSessionService.ComputeResultFingerprint(session.Id, session.OwnerId, result, true, LegacySubject));
            await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        return (session, result);
    }
}
