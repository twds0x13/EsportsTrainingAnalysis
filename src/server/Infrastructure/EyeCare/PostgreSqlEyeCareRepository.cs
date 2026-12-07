using EsportsTraining.Application.EyeCare;
using Npgsql;

namespace EsportsTraining.Infrastructure.EyeCare;

public sealed class PostgreSqlEyeCareRepository(NpgsqlDataSource dataSource) : IEyeCareRepository
{
    public async Task<EyeCareState> GetAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);
        var state = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return state;
    }

    public async Task<UpdateEyeCareIntervalOutcome> UpdateIntervalAsync(
        Guid accountId,
        int intervalMinutes,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);
        var current = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        if (current.IsRestRequired)
        {
            await transaction.CommitAsync(cancellationToken);
            return new UpdateEyeCareIntervalOutcome(UpdateEyeCareIntervalStatus.RestInProgress, current);
        }

        var requiredInterval = checked((long)intervalMinutes * EyeCareService.MillisecondsPerMinute);
        if (current.AccumulatedTrainingMilliseconds >= requiredInterval)
        {
            await using var due = new NpgsqlCommand("""
                UPDATE account_eye_care_state
                SET interval_minutes = @interval,
                    accumulated_training_ms = 0,
                    rest_until_utc = statement_timestamp() + @rest_duration,
                    training_eligible_after_utc = statement_timestamp() + @rest_duration
                WHERE account_id = @account_id;
                """, connection, transaction);
            due.Parameters.AddWithValue("interval", checked((short)intervalMinutes));
            due.Parameters.AddWithValue("rest_duration", TimeSpan.FromMinutes(EyeCareService.RequiredRestMinutes));
            due.Parameters.AddWithValue("account_id", accountId);
            await due.ExecuteNonQueryAsync(cancellationToken);
        }
        else
        {
            await using var update = new NpgsqlCommand("""
                UPDATE account_eye_care_state
                SET interval_minutes = @interval
                WHERE account_id = @account_id;
                """, connection, transaction);
            update.Parameters.AddWithValue("interval", checked((short)intervalMinutes));
            update.Parameters.AddWithValue("account_id", accountId);
            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        var updated = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new UpdateEyeCareIntervalOutcome(UpdateEyeCareIntervalStatus.Updated, updated);
    }

    public async Task<EyeCareState> RecordCompletedSessionAsync(
        Guid accountId,
        Guid sessionId,
        long activeTrainingMilliseconds,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await RecordCompletedSessionInTransactionAsync(
            connection, transaction, accountId, sessionId, activeTrainingMilliseconds, cancellationToken);
        var state = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return state;
    }

    public async Task<CompleteEyeCareRestOutcome> CompleteRestAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);
        var current = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        if (current.RestUntilUtc.HasValue && current.RestUntilUtc.Value > current.ServerTimeUtc)
        {
            await transaction.CommitAsync(cancellationToken);
            return new CompleteEyeCareRestOutcome(CompleteEyeCareRestStatus.NotElapsed, current);
        }

        if (current.RestUntilUtc.HasValue)
        {
            await using var complete = new NpgsqlCommand("""
                UPDATE account_eye_care_state
                SET accumulated_training_ms = 0,
                    rest_until_utc = NULL,
                    training_eligible_after_utc = clock_timestamp()
                WHERE account_id = @account_id AND rest_until_utc <= clock_timestamp();
                """, connection, transaction);
            complete.Parameters.AddWithValue("account_id", accountId);
            await complete.ExecuteNonQueryAsync(cancellationToken);
        }

        var state = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CompleteEyeCareRestOutcome(CompleteEyeCareRestStatus.Completed, state);
    }

    internal static async Task RecordCompletedSessionInTransactionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid accountId,
        Guid sessionId,
        long activeTrainingMilliseconds,
        CancellationToken cancellationToken)
    {
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);

        await using var contribution = new NpgsqlCommand("""
            INSERT INTO eye_care_session_contributions (
                session_id, account_id, active_training_ms, session_ended_at_utc, recorded_at_utc)
            SELECT session_id, @account_id, @duration, ended_at_utc, clock_timestamp()
            FROM training_sessions
            WHERE session_id = @session_id
              AND owner_id = @account_id
              AND lifecycle = 2
              AND active_duration_ms = @duration
            ON CONFLICT (session_id) DO NOTHING
            RETURNING session_ended_at_utc;
            """, connection, transaction);
        contribution.Parameters.AddWithValue("session_id", sessionId);
        contribution.Parameters.AddWithValue("account_id", accountId);
        contribution.Parameters.AddWithValue("duration", activeTrainingMilliseconds);
        DateTimeOffset? endedAtUtc = null;
        await using (var contributionReader = await contribution.ExecuteReaderAsync(cancellationToken))
        {
            if (await contributionReader.ReadAsync(cancellationToken))
                endedAtUtc = contributionReader.GetFieldValue<DateTimeOffset>(0);
        }
        var inserted = endedAtUtc.HasValue;

        if (!inserted)
        {
            await using var verify = new NpgsqlCommand("""
                SELECT EXISTS (
                    SELECT 1 FROM eye_care_session_contributions
                    WHERE session_id = @session_id AND account_id = @account_id AND active_training_ms = @duration)
                OR EXISTS (
                    SELECT 1 FROM training_sessions
                    WHERE session_id = @session_id AND owner_id = @account_id
                      AND lifecycle = 2 AND active_duration_ms = @duration);
                """, connection, transaction);
            verify.Parameters.AddWithValue("session_id", sessionId);
            verify.Parameters.AddWithValue("account_id", accountId);
            verify.Parameters.AddWithValue("duration", activeTrainingMilliseconds);
            if (await verify.ExecuteScalarAsync(cancellationToken) is not true)
                throw new InvalidOperationException("Eye-care time can only be recorded for the matching completed session result.");
            return;
        }

        var current = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        if (current.IsRestRequired ||
            (current.TrainingEligibleAfterUtc.HasValue && endedAtUtc!.Value <= current.TrainingEligibleAfterUtc.Value))
            return;
        var accumulated = checked(current.AccumulatedTrainingMilliseconds + activeTrainingMilliseconds);
        var requiredInterval = checked((long)current.IntervalMinutes * EyeCareService.MillisecondsPerMinute);
        if (accumulated >= requiredInterval)
        {
            await using var startRest = new NpgsqlCommand("""
                UPDATE account_eye_care_state
                SET accumulated_training_ms = 0,
                    rest_until_utc = clock_timestamp() + @rest_duration,
                    training_eligible_after_utc = clock_timestamp() + @rest_duration
                WHERE account_id = @account_id;
                """, connection, transaction);
            startRest.Parameters.AddWithValue("rest_duration", TimeSpan.FromMinutes(EyeCareService.RequiredRestMinutes));
            startRest.Parameters.AddWithValue("account_id", accountId);
            await startRest.ExecuteNonQueryAsync(cancellationToken);
        }
        else
        {
            await using var addTime = new NpgsqlCommand("""
                UPDATE account_eye_care_state
                SET accumulated_training_ms = @accumulated
                WHERE account_id = @account_id;
                """, connection, transaction);
            addTime.Parameters.AddWithValue("accumulated", accumulated);
            addTime.Parameters.AddWithValue("account_id", accountId);
            await addTime.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    public async Task<bool> IsRestRequiredAsync(Guid accountId, CancellationToken cancellationToken) =>
        (await GetAsync(accountId, cancellationToken)).IsRestRequired;

    public async Task<EyeCareState> RecordApplicationResumeAsync(
        Guid accountId, long closedDurationMilliseconds, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);
        if (closedDurationMilliseconds > TimeSpan.FromMinutes(5).TotalMilliseconds)
        {
            await using var reset = new NpgsqlCommand("""
                UPDATE account_eye_care_state
                SET accumulated_training_ms = 0,
                    training_eligible_after_utc = clock_timestamp()
                WHERE account_id = @account_id AND rest_until_utc IS NULL;
                """, connection, transaction);
            reset.Parameters.AddWithValue("account_id", accountId);
            await reset.ExecuteNonQueryAsync(cancellationToken);
        }
        var state = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return state;
    }

    public async Task<EyeCareState> StartDeveloperRestPreviewAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);
        await using (var command = new NpgsqlCommand("""
            UPDATE account_eye_care_state
            SET accumulated_training_ms = 0,
                rest_until_utc = statement_timestamp() + interval '5 minutes',
                training_eligible_after_utc = statement_timestamp() + interval '5 minutes'
            WHERE account_id = @account_id;
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("account_id", accountId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        var state = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return state;
    }

    public async Task<EyeCareState> ShortenDeveloperRestAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await EyeCareDatabaseLock.AcquireAsync(connection, transaction, accountId, cancellationToken);
        await EnsureStateAsync(connection, transaction, accountId, cancellationToken);
        await using (var command = new NpgsqlCommand("""
            UPDATE account_eye_care_state
            SET rest_until_utc = statement_timestamp() + interval '1 second',
                training_eligible_after_utc = statement_timestamp() + interval '1 second'
            WHERE account_id = @account_id AND rest_until_utc > statement_timestamp();
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("account_id", accountId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        var state = await ReadStateAsync(connection, transaction, accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return state;
    }

    internal static async Task EnsureStateAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO account_eye_care_state (account_id)
            VALUES (@account_id)
            ON CONFLICT (account_id) DO NOTHING;
            """, connection, transaction);
        command.Parameters.AddWithValue("account_id", accountId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<EyeCareState> ReadStateAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT interval_minutes, accumulated_training_ms, rest_until_utc,
                   training_eligible_after_utc, clock_timestamp()
            FROM account_eye_care_state WHERE account_id = @account_id;
            """, connection, transaction);
        command.Parameters.AddWithValue("account_id", accountId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("Eye-care state was not initialized.");
        return new EyeCareState(
            reader.GetInt16(0),
            reader.GetInt64(1),
            reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
            reader.GetFieldValue<DateTimeOffset>(4));
    }
}

internal static class EyeCareDatabaseLock
{
    internal const long AdvisoryLockSeed = 498_773_021;

    internal static async Task AcquireAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@account_id::text, @seed));",
            connection,
            transaction);
        command.Parameters.AddWithValue("account_id", accountId);
        command.Parameters.AddWithValue("seed", AdvisoryLockSeed);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
