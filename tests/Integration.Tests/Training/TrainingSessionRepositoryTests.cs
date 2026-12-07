using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Accounts;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Domain.Training;
using EsportsTraining.Infrastructure.Database;
using EsportsTraining.Infrastructure.Training;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;
using Xunit.Sdk;

namespace EsportsTraining.Integration.Tests.Training;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PostgreSqlCollection
{
    public const string Name = "PostgreSQL integration tests";
}

[Collection(PostgreSqlCollection.Name)]
public sealed class TrainingSessionRepositoryTests
{
    [Fact]
    public Task Create_is_idempotent_and_rejects_reused_id_with_different_content() =>
        WithRepository(async (repository, ownerId) =>
        {
            var session = NewSession(Guid.NewGuid(), ownerId);
            const string fingerprint = "create-fingerprint-1";

            var first = await repository.CreateAsync(session, fingerprint, CancellationToken.None);
            var replay = await repository.CreateAsync(session, fingerprint, CancellationToken.None);
            var conflict = await repository.CreateAsync(session, "different-fingerprint", CancellationToken.None);
            var directLookup = await repository.GetByIdAsync(session.Id, ownerId, CancellationToken.None);
            var history = await repository.GetHistoryAsync(ownerId, null, null, 20, null, null, CancellationToken.None);

            Assert.Equal(CreateSessionStatus.Created, first.Status);
            Assert.Equal(CreateSessionStatus.Replayed, replay.Status);
            Assert.Equal(CreateSessionStatus.Conflict, conflict.Status);
            Assert.Equal(session.Id, replay.Session!.SessionId);
            Assert.Equal("InProgress", directLookup?.Lifecycle);
            Assert.DoesNotContain(history, item => item.SessionId == session.Id);
        });

    [Fact]
    public Task Connectivity_batches_are_idempotent_and_completed_result_is_saved_once() =>
        WithRepository(async (repository, ownerId) =>
        {
            var session = NewSession(Guid.NewGuid(), ownerId);
            await repository.CreateAsync(session, $"create-{session.Id:N}", CancellationToken.None);
            var connected = new ConnectivityLogEvent(
                Guid.NewGuid(), 0, ConnectivityState.Connected, 0, session.CreatedAtUtc);
            var firstAppend = await repository.AppendConnectivityEventsAsync(
                session.Id, session.OwnerId, new[] { connected }, session.CreatedAtUtc.AddSeconds(1), CancellationToken.None);
            var replayAppend = await repository.AppendConnectivityEventsAsync(
                session.Id, session.OwnerId, new[] { connected }, session.CreatedAtUtc.AddSeconds(2), CancellationToken.None);

            var result = NewResult(session.CreatedAtUtc);
            var fingerprint = "result-fingerprint-1";
            var completed = await repository.CompleteAsync(
                session.Id, session.OwnerId, result, true, fingerprint,
                session.CreatedAtUtc.AddMinutes(2), CancellationToken.None);
            var replay = await repository.CompleteAsync(
                session.Id, session.OwnerId, result, true, fingerprint,
                session.CreatedAtUtc.AddMinutes(3), CancellationToken.None);
            var replayFinalLog = await repository.AppendConnectivityEventsAsync(
                session.Id, session.OwnerId, new[] { connected }, session.CreatedAtUtc.AddMinutes(3), CancellationToken.None);
            var conflict = await repository.CompleteAsync(
                session.Id, session.OwnerId, result, true, "different-result",
                session.CreatedAtUtc.AddMinutes(3), CancellationToken.None);
            var history = await repository.GetHistoryAsync(
                session.OwnerId, null, null, 20, null, null, CancellationToken.None);

            Assert.Equal(AppendConnectivityStatus.Appended, firstAppend.Status);
            Assert.Equal(AppendConnectivityStatus.Replayed, replayAppend.Status);
            Assert.Equal(CompleteSessionStatus.Completed, completed.Status);
            Assert.Equal(CompleteSessionStatus.Replayed, replay.Status);
            Assert.Equal(AppendConnectivityStatus.Replayed, replayFinalLog.Status);
            Assert.Equal(CompleteSessionStatus.Conflict, conflict.Status);
            Assert.Contains(history, item => item.SessionId == session.Id);
            Assert.Equal("GlobalEligible", history.Single(item => item.SessionId == session.Id).RankingScope);
        });

    [Fact]
    public Task Session_and_connectivity_events_are_scoped_to_owner() =>
        WithRepository(async (repository, ownerId) =>
        {
            var session = NewSession(Guid.NewGuid(), ownerId);
            await repository.CreateAsync(session, $"create-{session.Id:N}", CancellationToken.None);

            var wrongOwner = await repository.GetByIdAsync(
                session.Id, Guid.NewGuid(), CancellationToken.None);
            var appendWrongOwner = await repository.AppendConnectivityEventsAsync(
                session.Id,
                Guid.NewGuid(),
                new[]
                {
                    new ConnectivityLogEvent(Guid.NewGuid(), 0, ConnectivityState.Connected, 0, session.CreatedAtUtc)
                },
                session.CreatedAtUtc.AddSeconds(1),
                CancellationToken.None);

            Assert.Null(wrongOwner);
            Assert.Equal(AppendConnectivityStatus.NotFound, appendWrongOwner.Status);
        });

    [Fact]
    public Task Expired_unfinished_session_is_marked_and_not_returned_by_id() =>
        WithRepository(async (repository, ownerId) =>
        {
            var createdAt = DateTimeOffset.UtcNow.AddDays(-31);
            var session = TrainingSession.Create(
                Guid.NewGuid(),
                ownerId,
                ExerciseType.FixedTarget,
                EndCondition.TargetCount(20),
                "fixed-v1",
                "{}",
                true,
                createdAt);
            await repository.CreateAsync(session, $"create-{session.Id:N}", CancellationToken.None);

            var result = new TrainingResult(
                createdAt.AddMinutes(1),
                createdAt.AddMinutes(2),
                new TrainingMetrics(20, 0, 60000),
                pauseOccurred: false);
            var outcome = await repository.CompleteAsync(
                session.Id,
                ownerId,
                result,
                connectivityLogComplete: true,
                "expired-result",
                DateTimeOffset.UtcNow,
                CancellationToken.None);
            var visible = await repository.GetByIdAsync(session.Id, ownerId, CancellationToken.None);

            Assert.Equal(CompleteSessionStatus.Expired, outcome.Status);
            Assert.Null(visible);
        });

    [Fact]
    public async Task Fresh_schema_applies_all_embedded_migrations_once()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSQL")
            ?? Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=127.0.0.1;Port=5432;Database=esports_training;Username=esports_dev;Password=local-only-change-me";
        var schemaName = $"migration_test_{Guid.NewGuid():N}";
        await using var adminDataSource = NpgsqlDataSource.Create(connectionString);
        try
        {
            await using var probe = await adminDataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        }
        catch (NpgsqlException exception)
        {
            throw SkipException.ForSkip($"PostgreSQL is unavailable for migration tests: {exception.Message}");
        }

        try
        {
            await using (var connection = await adminDataSource.OpenConnectionAsync(TestContext.Current.CancellationToken))
            await using (var createSchema = new NpgsqlCommand($"CREATE SCHEMA {schemaName};", connection))
            {
                await createSchema.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            var isolatedBuilder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                SearchPath = schemaName
            };
            await using var isolatedDataSource = NpgsqlDataSource.Create(isolatedBuilder.ConnectionString);
            var initializer = new DatabaseInitializer(isolatedDataSource);
            await initializer.InitializeAsync(CancellationToken.None);
            await initializer.InitializeAsync(CancellationToken.None);

            await using var isolatedConnection = await isolatedDataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
            await using var versionsCommand = new NpgsqlCommand(
                "SELECT version FROM schema_migrations ORDER BY version;",
                isolatedConnection);
            await using var reader = await versionsCommand.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            var versions = new List<int>();
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                versions.Add(reader.GetInt32(0));
            }

            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, versions);
        }
        finally
        {
            await using var cleanupConnection = await adminDataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
            await using var dropSchema = new NpgsqlCommand($"DROP SCHEMA IF EXISTS {schemaName} CASCADE;", cleanupConnection);
            await dropSchema.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    private static async Task WithRepository(
        Func<PostgreSqlTrainingSessionRepository, Guid, Task> action)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PostgreSQL")
            ?? Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=127.0.0.1;Port=5432;Database=esports_training;Username=esports_dev;Password=local-only-change-me";
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        try
        {
            await using var probe = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        }
        catch (NpgsqlException exception)
        {
            throw SkipException.ForSkip($"PostgreSQL is unavailable for integration tests: {exception.Message}");
        }

        await new DatabaseInitializer(dataSource).InitializeAsync(CancellationToken.None);
        var account = await new PostgreSqlAccountRepository(dataSource).ResolveAsync(
            new ExternalIdentity("integration-test", Guid.NewGuid().ToString("N")), CancellationToken.None);
        var ownerId = account.AccountId;
        try
        {
            await action(new PostgreSqlTrainingSessionRepository(dataSource), ownerId);
        }
        finally
        {
            await using var connection = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand(
                "DELETE FROM training_sessions WHERE owner_id = @owner_id; DELETE FROM accounts WHERE account_id = @owner_id;", connection);
            command.Parameters.AddWithValue("owner_id", ownerId);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    private static TrainingSession NewSession(Guid id, Guid ownerId) => TrainingSession.Create(
        id,
        ownerId,
        ExerciseType.FixedTarget,
        EndCondition.TargetCount(20),
        "fixed-v1",
        "{}",
        true,
        DateTimeOffset.UtcNow);

    private static TrainingResult NewResult(DateTimeOffset createdAtUtc) => new(
        createdAtUtc.AddSeconds(1),
        createdAtUtc.AddSeconds(61),
        new TrainingMetrics(20, 3, 55000),
        pauseOccurred: false);
}
