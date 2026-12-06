using System.Text.Json;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Training;
using Npgsql;
using NpgsqlTypes;

namespace EsportsTraining.Infrastructure.Training;

public sealed class PostgreSqlTrainingSessionRepository : ITrainingSessionRepository
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgreSqlTrainingSessionRepository(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public async Task<CreateSessionOutcome> CreateAsync(
        TrainingSession session,
        string requestFingerprint,
        CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var conflictingId = await ReadSessionAsync(
            connection,
            transaction,
            session.Id,
            cancellationToken,
            forUpdate: true);
        if (conflictingId is not null &&
            (conflictingId.Value.OwnerId != session.OwnerId ||
             !MatchesCreateFingerprint(conflictingId.Value.Fingerprint, requestFingerprint,
                 session, conflictingId.Value.LegacyOwnerId)))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new CreateSessionOutcome(CreateSessionStatus.Conflict, conflictingId.Value.Item);
        }

        if (conflictingId?.Lifecycle == SessionLifecycle.InProgress &&
            conflictingId.Value.ExpiresAtUtc <= session.CreatedAtUtc)
        {
            await MarkExpiredAsync(connection, transaction, session.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new CreateSessionOutcome(CreateSessionStatus.Expired, conflictingId.Value.Item with
            {
                Lifecycle = SessionLifecycle.Expired.ToString()
            });
        }

        if (conflictingId is null || conflictingId.Value.Lifecycle == SessionLifecycle.InProgress)
        {
            await EsportsTraining.Infrastructure.EyeCare.EyeCareDatabaseLock.AcquireAsync(
                connection, transaction, session.OwnerId, cancellationToken);
            await EsportsTraining.Infrastructure.EyeCare.PostgreSqlEyeCareRepository.EnsureStateAsync(
                connection, transaction, session.OwnerId, cancellationToken);
            await EsportsTraining.Infrastructure.EyeCare.PostgreSqlEyeCareRepository.ClearExpiredRestAsync(
                connection, transaction, session.OwnerId, cancellationToken);
            await using var restCheck = new NpgsqlCommand("""
                SELECT rest_until_utc > clock_timestamp()
                FROM account_eye_care_state WHERE account_id = @account_id;
                """, connection, transaction);
            restCheck.Parameters.AddWithValue("account_id", session.OwnerId);
            if (await restCheck.ExecuteScalarAsync(cancellationToken) is true)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new CreateSessionOutcome(CreateSessionStatus.EyeCareRestRequired, null);
            }
        }

        await using (var insert = new NpgsqlCommand("""
            INSERT INTO training_sessions (
                session_id, owner_id, exercise_type, end_condition_type, end_condition_value,
                configuration_version, configuration_snapshot_json, is_standard_configuration,
                lifecycle, created_at_utc, expires_at_utc, sync_status, create_fingerprint)
            VALUES (
                @session_id, @owner_id, @exercise_type, @end_condition_type, @end_condition_value,
                @configuration_version, @configuration_snapshot_json, @is_standard_configuration,
                @lifecycle, @created_at_utc, @expires_at_utc, @sync_status, @create_fingerprint)
            ON CONFLICT (session_id) DO NOTHING;
            """, connection, transaction))
        {
            Add(insert, "session_id", session.Id);
            Add(insert, "owner_id", session.OwnerId);
            Add(insert, "exercise_type", (short)session.ExerciseType);
            Add(insert, "end_condition_type", (short)session.EndCondition.Type);
            Add(insert, "end_condition_value", session.EndCondition.Value);
            Add(insert, "configuration_version", session.ConfigurationVersion);
            Add(insert, "configuration_snapshot_json", NpgsqlDbType.Jsonb, session.ConfigurationSnapshotJson);
            Add(insert, "is_standard_configuration", session.IsStandardConfiguration);
            Add(insert, "lifecycle", (short)session.Lifecycle);
            Add(insert, "created_at_utc", session.CreatedAtUtc);
            Add(insert, "expires_at_utc", session.ExpiresAtUtc);
            Add(insert, "sync_status", (short)session.SyncStatus);
            Add(insert, "create_fingerprint", requestFingerprint);
            var rows = await insert.ExecuteNonQueryAsync(cancellationToken);

            var row = await ReadSessionAsync(
                connection,
                transaction,
                session.Id,
                cancellationToken);
            if (row is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new CreateSessionOutcome(CreateSessionStatus.Conflict, MapHistoryItem(session));
            }

            if (row.Value.OwnerId != session.OwnerId ||
                !MatchesCreateFingerprint(row.Value.Fingerprint, requestFingerprint,
                    session, row.Value.LegacyOwnerId))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new CreateSessionOutcome(CreateSessionStatus.Conflict, row.Value.Item);
            }

            await transaction.CommitAsync(cancellationToken);
            return new CreateSessionOutcome(
                rows == 1 ? CreateSessionStatus.Created : CreateSessionStatus.Replayed,
                row.Value.Item);
        }
    }

    public async Task<AppendConnectivityOutcome> AppendConnectivityEventsAsync(
        Guid sessionId,
        Guid ownerId,
        IReadOnlyList<ConnectivityLogEvent> events,
        DateTimeOffset receivedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var sessionRow = await ReadSessionAsync(connection, transaction, sessionId, cancellationToken, forUpdate: true);
        if (sessionRow is null || sessionRow.Value.OwnerId != ownerId)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AppendConnectivityOutcome(AppendConnectivityStatus.NotFound, 0);
        }

        if (sessionRow.Value.Lifecycle == SessionLifecycle.Expired ||
            receivedAtUtc.ToUniversalTime() >= sessionRow.Value.ExpiresAtUtc)
        {
            if (sessionRow.Value.Lifecycle != SessionLifecycle.Expired)
            {
                await MarkExpiredAsync(connection, transaction, sessionId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return new AppendConnectivityOutcome(AppendConnectivityStatus.Expired, 0);
        }

        if (sessionRow.Value.Lifecycle == SessionLifecycle.Completed)
        {
            try
            {
                var completedSession = await LoadDomainSessionAsync(
                    connection,
                    transaction,
                    sessionId,
                    cancellationToken);
                var storedEvents = await LoadConnectivityEventsAsync(
                    connection,
                    transaction,
                    sessionId,
                    cancellationToken);
                completedSession!.AppendConnectivityEvents(storedEvents, receivedAtUtc);
                var storedCount = completedSession.ConnectivityEvents.Count;
                completedSession.AppendConnectivityEvents(events, receivedAtUtc);
                if (completedSession.ConnectivityEvents.Count == storedCount)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return new AppendConnectivityOutcome(AppendConnectivityStatus.Replayed, 0);
                }
            }
            catch (InvalidOperationException)
            {
            }

            await transaction.RollbackAsync(cancellationToken);
            return new AppendConnectivityOutcome(AppendConnectivityStatus.Completed, 0);
        }

        if (sessionRow.Value.Lifecycle != SessionLifecycle.InProgress)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AppendConnectivityOutcome(
                sessionRow.Value.Lifecycle == SessionLifecycle.Completed
                    ? AppendConnectivityStatus.Completed
                    : AppendConnectivityStatus.Conflict,
                0);
        }

        if (events.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return new AppendConnectivityOutcome(AppendConnectivityStatus.Replayed, 0);
        }

        var domainSession = await LoadDomainSessionAsync(connection, transaction, sessionId, cancellationToken);
        if (domainSession is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AppendConnectivityOutcome(AppendConnectivityStatus.NotFound, 0);
        }

        try
        {
            var existingEvents = await LoadConnectivityEventsAsync(
                connection,
                transaction,
                sessionId,
                cancellationToken);
            domainSession.AppendConnectivityEvents(existingEvents, receivedAtUtc);
            domainSession.AppendConnectivityEvents(events, receivedAtUtc);
        }
        catch (InvalidOperationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AppendConnectivityOutcome(AppendConnectivityStatus.Conflict, 0);
        }

        var inserted = 0;
        foreach (var item in events)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO session_connectivity_events (
                    session_id, event_id, sequence_number, state,
                    elapsed_since_start_ms, observed_at_utc)
                VALUES (@session_id, @event_id, @sequence, @state, @elapsed, @observed)
                ON CONFLICT (session_id, event_id) DO NOTHING;
                """, connection, transaction);
            Add(command, "session_id", sessionId);
            Add(command, "event_id", item.EventId);
            Add(command, "sequence", item.Sequence);
            Add(command, "state", (short)item.State);
            Add(command, "elapsed", item.ElapsedSinceSessionStartMs);
            Add(command, "observed", item.ObservedAtUtc);
            inserted += await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        var status = inserted == 0 ? AppendConnectivityStatus.Replayed : AppendConnectivityStatus.Appended;
        return new AppendConnectivityOutcome(status, inserted);
    }

    public async Task<CompleteSessionOutcome> CompleteAsync(
        Guid sessionId,
        Guid ownerId,
        TrainingResult result,
        bool connectivityLogComplete,
        string requestFingerprint,
        DateTimeOffset submittedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var existing = await ReadSessionAsync(connection, transaction, sessionId, cancellationToken, forUpdate: true);
        if (existing is null || existing.Value.OwnerId != ownerId)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new CompleteSessionOutcome(CompleteSessionStatus.NotFound, null);
        }

        if (!string.IsNullOrEmpty(existing.Value.ResultFingerprint))
        {
            if (!(string.Equals(existing.Value.ResultFingerprint, requestFingerprint, StringComparison.Ordinal) ||
                 (existing.Value.LegacyOwnerId is not null && string.Equals(
                     existing.Value.ResultFingerprint,
                     TrainingSessionService.ComputeResultFingerprint(
                         sessionId, ownerId, result, connectivityLogComplete, existing.Value.LegacyOwnerId),
                     StringComparison.Ordinal))))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new CompleteSessionOutcome(CompleteSessionStatus.Conflict, existing.Value.Item);
            }

            await transaction.CommitAsync(cancellationToken);
            return new CompleteSessionOutcome(CompleteSessionStatus.Replayed, existing.Value.Item);
        }

        if (existing.Value.Lifecycle == SessionLifecycle.Expired ||
            submittedAtUtc.ToUniversalTime() >= existing.Value.ExpiresAtUtc)
        {
            if (existing.Value.Lifecycle != SessionLifecycle.Expired)
            {
                await MarkExpiredAsync(connection, transaction, sessionId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return new CompleteSessionOutcome(CompleteSessionStatus.Expired, null);
        }

        if (existing.Value.Lifecycle != SessionLifecycle.InProgress)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new CompleteSessionOutcome(CompleteSessionStatus.Conflict, existing.Value.Item);
        }

        var session = await LoadDomainSessionAsync(connection, transaction, sessionId, cancellationToken);
        if (session is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new CompleteSessionOutcome(CompleteSessionStatus.NotFound, null);
        }

        var connectivityEvents = await LoadConnectivityEventsAsync(
            connection,
            transaction,
            sessionId,
            cancellationToken);
        session.AppendConnectivityEvents(connectivityEvents, submittedAtUtc);
        session.Complete(result, connectivityLogComplete, submittedAtUtc);

        await using (var update = new NpgsqlCommand("""
            UPDATE training_sessions
            SET lifecycle = @lifecycle,
                started_at_utc = @started,
                ended_at_utc = @ended,
                result_submitted_at_utc = @submitted,
                active_duration_ms = @duration,
                result_validity = @validity,
                invalid_reason_codes = @invalid_reasons,
                ranking_scope = @ranking_scope,
                sync_status = @sync_status,
                connectivity_log_complete = @connectivity_complete,
                result_fingerprint = @result_fingerprint,
                valid_click_count = @valid_click_count,
                invalid_click_count = @invalid_click_count,
                exercise_metrics_json = @exercise_metrics
            WHERE session_id = @session_id;
            """, connection, transaction))
        {
            Add(update, "session_id", sessionId);
            Add(update, "lifecycle", (short)session.Lifecycle);
            Add(update, "started", session.StartedAtUtc!.Value);
            Add(update, "ended", session.EndedAtUtc!.Value);
            Add(update, "submitted", session.ResultSubmittedAtUtc!.Value);
            Add(update, "duration", session.ActiveDurationMs!.Value);
            Add(update, "validity", (short)session.ResultValidity!.Value);
            Add(update, "invalid_reasons", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
                session.InvalidReasonCodes.Select(item => (short)item).ToArray());
            Add(update, "ranking_scope", session.RankingScope is null
                ? DBNull.Value
                : (object)(short)session.RankingScope.Value);
            Add(update, "sync_status", (short)session.SyncStatus);
            Add(update, "connectivity_complete", session.ConnectivityLogComplete);
            Add(update, "result_fingerprint", requestFingerprint);
            Add(update, "valid_click_count", result.Metrics.ValidClickCount);
            Add(update, "invalid_click_count", result.Metrics.InvalidClickCount);
            Add(update, "exercise_metrics", NpgsqlDbType.Jsonb,
                JsonSerializer.Serialize(result.Metrics.ExerciseMetrics));
            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        await EsportsTraining.Infrastructure.EyeCare.EyeCareDatabaseLock.AcquireAsync(
            connection, transaction, ownerId, cancellationToken);
        await EsportsTraining.Infrastructure.EyeCare.PostgreSqlEyeCareRepository.RecordCompletedSessionInTransactionAsync(
            connection, transaction, ownerId, sessionId, session.ActiveDurationMs!.Value,
            cancellationToken);

        var updated = await ReadSessionAsync(connection, transaction, sessionId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CompleteSessionOutcome(CompleteSessionStatus.Completed, updated!.Value.Item);
    }

    public async Task<IReadOnlyList<SessionHistoryItem>> GetHistoryAsync(
        Guid ownerId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int pageSize,
        DateTimeOffset? beforeSubmittedAtUtc,
        Guid? beforeSessionId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT session_id, exercise_type, end_condition_type, end_condition_value,
                   configuration_version, configuration_snapshot_json::text, lifecycle,
                   result_validity, invalid_reason_codes, ranking_scope, sync_status,
                   created_at_utc, expires_at_utc, started_at_utc, ended_at_utc,
                   result_submitted_at_utc, active_duration_ms, valid_click_count,
                   invalid_click_count, exercise_metrics_json::text
            FROM training_sessions
            WHERE owner_id = @owner_id
              AND lifecycle = @completed
              AND (@from_utc IS NULL OR ended_at_utc >= @from_utc)
              AND (@to_utc IS NULL OR ended_at_utc < @to_utc)
              AND (@before_submitted IS NULL OR
                   (result_submitted_at_utc, session_id) < (@before_submitted, @before_id))
            ORDER BY result_submitted_at_utc DESC, session_id DESC
            LIMIT @limit;
            """, connection);
        Add(command, "owner_id", ownerId);
        Add(command, "completed", (short)SessionLifecycle.Completed);
        AddNullableTimestamp(command, "from_utc", fromUtc);
        AddNullableTimestamp(command, "to_utc", toUtc);
        AddNullableTimestamp(command, "before_submitted", beforeSubmittedAtUtc);
        command.Parameters.Add(new NpgsqlParameter("before_id", NpgsqlDbType.Uuid)
        {
            Value = beforeSessionId is null ? DBNull.Value : beforeSessionId.Value
        });
        Add(command, "limit", pageSize);

        var items = new List<SessionHistoryItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadHistoryItem(reader));
        }

        return items;
    }

    public async Task<SessionHistoryItem?> GetByIdAsync(
        Guid sessionId,
        Guid ownerId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var expire = new NpgsqlCommand("""
            UPDATE training_sessions
            SET lifecycle = @expired
            WHERE session_id = @session_id AND owner_id = @owner_id
              AND lifecycle = @in_progress AND expires_at_utc <= @now;
            """, connection, transaction))
        {
            Add(expire, "expired", (short)SessionLifecycle.Expired);
            Add(expire, "session_id", sessionId);
            Add(expire, "owner_id", ownerId);
            Add(expire, "in_progress", (short)SessionLifecycle.InProgress);
            Add(expire, "now", DateTimeOffset.UtcNow);
            await expire.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand("""
            SELECT session_id, exercise_type, end_condition_type, end_condition_value,
                   configuration_version, configuration_snapshot_json::text, lifecycle,
                   result_validity, invalid_reason_codes, ranking_scope, sync_status,
                   created_at_utc, expires_at_utc, started_at_utc, ended_at_utc,
                   result_submitted_at_utc, active_duration_ms, valid_click_count,
                   invalid_click_count, exercise_metrics_json::text
            FROM training_sessions
            WHERE session_id = @session_id AND owner_id = @owner_id
              AND lifecycle IN (@in_progress, @completed);
            """, connection, transaction);
        Add(command, "session_id", sessionId);
        Add(command, "owner_id", ownerId);
        Add(command, "in_progress", (short)SessionLifecycle.InProgress);
        Add(command, "completed", (short)SessionLifecycle.Completed);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var item = await reader.ReadAsync(cancellationToken)
            ? ReadHistoryItem(reader)
            : null;
        await reader.DisposeAsync();
        await transaction.CommitAsync(cancellationToken);
        return item;
    }

    private static bool MatchesCreateFingerprint(
        string stored, string supplied, TrainingSession session, string? legacyOwnerId) =>
        string.Equals(stored, supplied, StringComparison.Ordinal) ||
        (legacyOwnerId is not null && string.Equals(stored,
            TrainingSessionService.ComputeCreateFingerprint(session, legacyOwnerId), StringComparison.Ordinal));

    private async Task<(Guid OwnerId, string Fingerprint, SessionLifecycle Lifecycle,
        DateTimeOffset ExpiresAtUtc, string? ResultFingerprint, SessionHistoryItem Item, string? LegacyOwnerId)?> ReadSessionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid sessionId,
        CancellationToken cancellationToken,
        bool forUpdate = false)
    {
        var suffix = forUpdate ? " FOR UPDATE" : string.Empty;
        await using var command = new NpgsqlCommand($"""
            SELECT owner_id, create_fingerprint, lifecycle, expires_at_utc,
                   result_fingerprint, session_id, exercise_type, end_condition_type,
                   end_condition_value, configuration_version, configuration_snapshot_json::text,
                   lifecycle, result_validity, invalid_reason_codes, ranking_scope, sync_status,
                   created_at_utc, expires_at_utc, started_at_utc, ended_at_utc,
                   result_submitted_at_utc, active_duration_ms, valid_click_count,
                   invalid_click_count, exercise_metrics_json::text, legacy_owner_id
            FROM training_sessions WHERE session_id = @session_id{suffix};
            """, connection, transaction);
        Add(command, "session_id", sessionId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (
            reader.GetGuid(0),
            reader.GetString(1),
            (SessionLifecycle)reader.GetInt16(2),
            reader.GetFieldValue<DateTimeOffset>(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            ReadHistoryItem(reader, offset: 5),
            reader.IsDBNull(25) ? null : reader.GetString(25));
    }

    private async Task<TrainingSession?> LoadDomainSessionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT owner_id, exercise_type, end_condition_type, end_condition_value,
                   configuration_version, configuration_snapshot_json::text,
                   is_standard_configuration, created_at_utc
            FROM training_sessions WHERE session_id = @session_id;
            """, connection, transaction);
        Add(command, "session_id", sessionId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var ownerId = reader.GetGuid(0);
        var exercise = (ExerciseType)reader.GetInt16(1);
        var endType = (EndConditionType)reader.GetInt16(2);
        var endValue = reader.GetInt32(3);
        var version = reader.GetString(4);
        var snapshot = reader.GetString(5);
        var isStandard = reader.GetBoolean(6);
        var created = reader.GetFieldValue<DateTimeOffset>(7);
        var endCondition = endType switch
        {
            EndConditionType.Countdown => EndCondition.Countdown(endValue),
            EndConditionType.TargetCount => EndCondition.TargetCount(endValue),
            _ => throw new InvalidOperationException("Stored end condition is invalid.")
        };
        return TrainingSession.Create(sessionId, ownerId, exercise, endCondition, version, snapshot, isStandard, created);
    }

    private async Task<IReadOnlyList<ConnectivityLogEvent>> LoadConnectivityEventsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT event_id, sequence_number, state, elapsed_since_start_ms, observed_at_utc
            FROM session_connectivity_events
            WHERE session_id = @session_id
            ORDER BY sequence_number;
            """, connection, transaction);
        Add(command, "session_id", sessionId);
        var events = new List<ConnectivityLogEvent>();
        long expectedSequence = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var item = new ConnectivityLogEvent(
                reader.GetGuid(0),
                reader.GetInt64(1),
                (ConnectivityState)reader.GetInt16(2),
                reader.GetInt64(3),
                reader.GetFieldValue<DateTimeOffset>(4));
            if (item.Sequence != expectedSequence)
            {
                throw new InvalidOperationException("Stored connectivity log has a sequence gap.");
            }

            events.Add(item);
            expectedSequence++;
        }

        return events;
    }

    private static SessionHistoryItem ReadHistoryItem(NpgsqlDataReader reader, int offset = 0)
    {
        var invalidReasons = reader.IsDBNull(offset + 8)
            ? Array.Empty<string>()
            : reader.GetFieldValue<short[]>(offset + 8)
                .Select(value => ((InvalidReasonCode)value).ToString())
                .ToArray();
        return new SessionHistoryItem(
            reader.GetGuid(offset),
            ((ExerciseType)reader.GetInt16(offset + 1)).ToString(),
            ((EndConditionType)reader.GetInt16(offset + 2)).ToString(),
            reader.GetInt32(offset + 3),
            reader.GetString(offset + 4),
            reader.GetString(offset + 5),
            ((SessionLifecycle)reader.GetInt16(offset + 6)).ToString(),
            reader.IsDBNull(offset + 7) ? null : ((ResultValidity)reader.GetInt16(offset + 7)).ToString(),
            invalidReasons,
            reader.IsDBNull(offset + 9) ? null : ((RankingScope)reader.GetInt16(offset + 9)).ToString(),
            ((SyncStatus)reader.GetInt16(offset + 10)).ToString(),
            reader.GetFieldValue<DateTimeOffset>(offset + 11),
            reader.GetFieldValue<DateTimeOffset>(offset + 12),
            reader.IsDBNull(offset + 13) ? null : reader.GetFieldValue<DateTimeOffset>(offset + 13),
            reader.IsDBNull(offset + 14) ? null : reader.GetFieldValue<DateTimeOffset>(offset + 14),
            reader.IsDBNull(offset + 15) ? null : reader.GetFieldValue<DateTimeOffset>(offset + 15),
            reader.IsDBNull(offset + 16) ? null : reader.GetInt64(offset + 16),
            reader.IsDBNull(offset + 17) ? null : reader.GetInt64(offset + 17),
            reader.IsDBNull(offset + 18) ? null : reader.GetInt64(offset + 18),
            reader.IsDBNull(offset + 19) ? null : reader.GetString(offset + 19));
    }

    private static SessionHistoryItem MapHistoryItem(TrainingSession session) => new(
        session.Id,
        session.ExerciseType.ToString(),
        session.EndCondition.Type.ToString(),
        session.EndCondition.Value,
        session.ConfigurationVersion,
        session.ConfigurationSnapshotJson,
        session.Lifecycle.ToString(),
        session.ResultValidity?.ToString(),
        session.InvalidReasonCodes.Select(item => item.ToString()).ToArray(),
        session.RankingScope?.ToString(),
        session.SyncStatus.ToString(),
        session.CreatedAtUtc,
        session.ExpiresAtUtc,
        session.StartedAtUtc,
        session.EndedAtUtc,
        session.ResultSubmittedAtUtc,
        session.ActiveDurationMs,
        session.Metrics?.ValidClickCount,
        session.Metrics?.InvalidClickCount,
        session.Metrics is null ? null : JsonSerializer.Serialize(session.Metrics.ExerciseMetrics));

    private static void Add(NpgsqlCommand command, string name, object value) =>
        command.Parameters.AddWithValue(name, value);

    private static void Add(NpgsqlCommand command, string name, NpgsqlDbType type, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value });

    private static void AddNullableTimestamp(
        NpgsqlCommand command,
        string name,
        DateTimeOffset? value) => command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.TimestampTz)
        {
            Value = value is null ? DBNull.Value : value.Value.ToUniversalTime()
        });

    private static async Task MarkExpiredAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE training_sessions
            SET lifecycle = @expired
            WHERE session_id = @session_id AND lifecycle = @in_progress;
            """, connection, transaction);
        Add(command, "expired", (short)SessionLifecycle.Expired);
        Add(command, "session_id", sessionId);
        Add(command, "in_progress", (short)SessionLifecycle.InProgress);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
