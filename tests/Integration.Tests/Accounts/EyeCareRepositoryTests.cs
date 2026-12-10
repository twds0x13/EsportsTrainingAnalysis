using EsportsTraining.Application.EyeCare;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Accounts;
using EsportsTraining.Domain.Training;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Infrastructure.EyeCare;
using EsportsTraining.Infrastructure.Training;
using Xunit;

namespace EsportsTraining.Integration.Tests.Accounts;

public sealed class EyeCareRepositoryTests
{
    [Fact]
    public async Task Completed_session_time_is_counted_once_and_starts_rest_at_the_interval()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "session-contribution"), TestContext.Current.CancellationToken);
        var sessions = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var eyeCare = new PostgreSqlEyeCareRepository(database.DataSource);
        var createdAt = DateTimeOffset.UtcNow.AddMinutes(-32);
        var session = TrainingSession.Create(Guid.NewGuid(), account.AccountId, ExerciseType.FixedTarget,
            EndCondition.TargetCount(20), "fixed-v1", "{}", true, createdAt);
        await sessions.CreateAsync(session, "created", TestContext.Current.CancellationToken);
        await sessions.AppendConnectivityEventsAsync(session.Id, account.AccountId,
            new[] { new ConnectivityLogEvent(Guid.NewGuid(), 0, ConnectivityState.Connected, 0, createdAt) },
            createdAt.AddSeconds(1), TestContext.Current.CancellationToken);
        var result = new TrainingResult(createdAt.AddSeconds(1), createdAt.AddMinutes(31),
            new TrainingMetrics(20, 0, 30L * EyeCareService.MillisecondsPerMinute), false);
        var completion = await sessions.CompleteAsync(session.Id, account.AccountId, result, true, "completed",
            DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        Assert.Equal(CompleteSessionStatus.Completed, completion.Status);

        var first = await eyeCare.RecordCompletedSessionAsync(account.AccountId, session.Id,
            result.Metrics.ActiveDurationMs, TestContext.Current.CancellationToken);
        var replay = await eyeCare.RecordCompletedSessionAsync(account.AccountId, session.Id,
            result.Metrics.ActiveDurationMs, TestContext.Current.CancellationToken);

        Assert.True(first.IsRestRequired);
        Assert.Equal(EyeCareService.DefaultIntervalMinutes, first.IntervalMinutes);
        Assert.Equal(0, first.AccumulatedTrainingMilliseconds);
        Assert.Equal(first.RestUntilUtc, replay.RestUntilUtc);
        Assert.Equal(1, await database.CountAsync("eye_care_session_contributions"));
    }

    [Fact]
    public async Task Session_creation_remains_denied_after_rest_until_explicit_confirmation()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "session-rest-gate"), TestContext.Current.CancellationToken);
        var eyeCare = new PostgreSqlEyeCareRepository(database.DataSource);
        await eyeCare.GetAsync(account.AccountId, TestContext.Current.CancellationToken);
        await using (var seed = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET accumulated_training_ms = @threshold WHERE account_id = @account;
            """))
        {
            seed.Parameters.AddWithValue("threshold", 30L * EyeCareService.MillisecondsPerMinute);
            seed.Parameters.AddWithValue("account", account.AccountId);
            await seed.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        await eyeCare.UpdateIntervalAsync(account.AccountId, 30, TestContext.Current.CancellationToken);

        var sessions = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var session = TrainingSession.Create(Guid.NewGuid(), account.AccountId, ExerciseType.FixedTarget,
            EndCondition.TargetCount(20), "fixed-v1", "{}", true, DateTimeOffset.UtcNow);
        var blocked = await sessions.CreateAsync(session, "create-1", TestContext.Current.CancellationToken);
        Assert.Equal(CreateSessionStatus.EyeCareRestRequired, blocked.Status);
        Assert.Null(await sessions.GetByIdAsync(session.Id, account.AccountId, TestContext.Current.CancellationToken));

        await using (var expire = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET rest_until_utc = clock_timestamp() - interval '1 second'
            WHERE account_id = @account;
            """))
        {
            expire.Parameters.AddWithValue("account", account.AccountId);
            await expire.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        var pending = await eyeCare.GetAsync(account.AccountId, TestContext.Current.CancellationToken);
        Assert.True(pending.IsRestRequired);
        Assert.NotNull(pending.RestUntilUtc);
        Assert.True(pending.RestUntilUtc.GetValueOrDefault() < pending.ServerTimeUtc);

        var stillBlocked = await sessions.CreateAsync(session, "create-1", TestContext.Current.CancellationToken);
        Assert.Equal(CreateSessionStatus.EyeCareRestRequired, stillBlocked.Status);

        var completed = await eyeCare.CompleteRestAsync(account.AccountId, TestContext.Current.CancellationToken);
        Assert.Equal(CompleteEyeCareRestStatus.Completed, completed.Status);
        Assert.False(completed.State.IsRestRequired);
        Assert.Null(completed.State.RestUntilUtc);
        Assert.True(completed.State.TrainingEligibleAfterUtc.GetValueOrDefault() > pending.RestUntilUtc.GetValueOrDefault());

        var allowed = await sessions.CreateAsync(session, "create-1", TestContext.Current.CancellationToken);
        Assert.Equal(CreateSessionStatus.Created, allowed.Status);
    }

    [Fact]
    public async Task Developer_rest_preview_starts_a_five_minute_rest_that_can_be_shortened_to_one_second()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "developer-rest-preview"), TestContext.Current.CancellationToken);
        var eyeCare = new PostgreSqlEyeCareRepository(database.DataSource);
        var started = await eyeCare.StartDeveloperRestPreviewAsync(account.AccountId, TestContext.Current.CancellationToken);

        Assert.True(started.IsRestRequired);
        Assert.Equal(0, started.AccumulatedTrainingMilliseconds);
        Assert.NotNull(started.RestUntilUtc);
        Assert.InRange((started.RestUntilUtc.Value - started.ServerTimeUtc).TotalMilliseconds, 299_000, 300_000);

        var shortened = await eyeCare.ShortenDeveloperRestAsync(account.AccountId, TestContext.Current.CancellationToken);
        Assert.True(shortened.IsRestRequired);
        Assert.NotNull(shortened.RestUntilUtc);
        Assert.InRange((shortened.RestUntilUtc.Value - shortened.ServerTimeUtc).TotalMilliseconds, 1, 1000);
    }

    [Fact]
    public async Task Shorten_developer_rest_does_not_start_a_rest_when_none_is_active()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "developer-rest-not-active"), TestContext.Current.CancellationToken);
        var eyeCare = new PostgreSqlEyeCareRepository(database.DataSource);

        var state = await eyeCare.ShortenDeveloperRestAsync(account.AccountId, TestContext.Current.CancellationToken);

        Assert.False(state.IsRestRequired);
        Assert.Null(state.RestUntilUtc);
    }

    [Fact]
    public async Task Delayed_session_result_ended_before_a_long_close_does_not_restore_reset_training_time()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "delayed-session-after-close"), TestContext.Current.CancellationToken);
        var eyeCare = new PostgreSqlEyeCareRepository(database.DataSource);
        await eyeCare.GetAsync(account.AccountId, TestContext.Current.CancellationToken);
        var sessions = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var createdAt = DateTimeOffset.UtcNow.AddMinutes(-8);
        var session = TrainingSession.Create(Guid.NewGuid(), account.AccountId, ExerciseType.FixedTarget,
            EndCondition.TargetCount(20), "fixed-v1", "{}", true, createdAt);
        await sessions.CreateAsync(session, "delayed-close", TestContext.Current.CancellationToken);
        await using (var schemaCheck = database.DataSource.CreateCommand("""
            SELECT count(*) FROM information_schema.columns
            WHERE table_schema = current_schema()
              AND table_name = 'eye_care_session_contributions'
              AND column_name = 'session_ended_at_utc';
            """))
        {
            Assert.Equal(1L, (long)(await schemaCheck.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
        }

        var afterClose = await eyeCare.RecordApplicationResumeAsync(
            account.AccountId, 300_001, TestContext.Current.CancellationToken);
        Assert.Equal(0, afterClose.AccumulatedTrainingMilliseconds);
        Assert.NotNull(afterClose.TrainingEligibleAfterUtc);

        var endedAt = createdAt.AddMinutes(2);
        var result = new TrainingResult(createdAt.AddMinutes(1), endedAt,
            new TrainingMetrics(20, 0, 60_000), pauseOccurred: false);
        var completed = await sessions.CompleteAsync(session.Id, account.AccountId, result, true, "delayed-result",
            DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        Assert.Equal(CompleteSessionStatus.Completed, completed.Status);

        var synchronized = await eyeCare.GetAsync(account.AccountId, TestContext.Current.CancellationToken);
        Assert.Equal(0, synchronized.AccumulatedTrainingMilliseconds);
        Assert.Equal(1, await database.CountAsync("eye_care_session_contributions"));
    }

    [Fact]
    public async Task Application_close_longer_than_five_minutes_resets_training_time_but_does_not_cancel_an_active_rest()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "resume-rule"), TestContext.Current.CancellationToken);
        var eyeCare = new PostgreSqlEyeCareRepository(database.DataSource);
        await eyeCare.GetAsync(account.AccountId, TestContext.Current.CancellationToken);
        await using (var seed = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET accumulated_training_ms = 12000 WHERE account_id = @account;
            """))
        {
            seed.Parameters.AddWithValue("account", account.AccountId);
            await seed.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        var exactlyFive = await eyeCare.RecordApplicationResumeAsync(account.AccountId, 300_000, TestContext.Current.CancellationToken);
        Assert.Equal(12000, exactlyFive.AccumulatedTrainingMilliseconds);
        var overFive = await eyeCare.RecordApplicationResumeAsync(account.AccountId, 300_001, TestContext.Current.CancellationToken);
        Assert.Equal(0, overFive.AccumulatedTrainingMilliseconds);

        await using (var lockRest = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET rest_until_utc = clock_timestamp() + interval '4 minutes'
            WHERE account_id = @account;
            """))
        {
            lockRest.Parameters.AddWithValue("account", account.AccountId);
            await lockRest.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        var stillResting = await eyeCare.RecordApplicationResumeAsync(account.AccountId, 600_000, TestContext.Current.CancellationToken);
        Assert.True(stillResting.IsRestRequired);
    }
}
