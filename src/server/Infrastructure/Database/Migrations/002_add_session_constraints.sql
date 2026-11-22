DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_owner_id') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_owner_id CHECK (length(owner_id) > 0);
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_lifecycle') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_lifecycle CHECK (lifecycle BETWEEN 1 AND 3);
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_result_validity') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_result_validity
            CHECK (result_validity IS NULL OR result_validity IN (1, 2));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_sync_status') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_sync_status CHECK (sync_status BETWEEN 1 AND 4);
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_durations') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_durations CHECK (
                (active_duration_ms IS NULL OR active_duration_ms >= 0) AND
                (valid_click_count IS NULL OR valid_click_count >= 0) AND
                (invalid_click_count IS NULL OR invalid_click_count >= 0));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_completion') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_completion CHECK (
                (lifecycle = 1 AND ended_at_utc IS NULL AND result_submitted_at_utc IS NULL) OR
                (lifecycle = 2 AND ended_at_utc IS NOT NULL AND result_submitted_at_utc IS NOT NULL) OR
                (lifecycle = 3 AND result_submitted_at_utc IS NULL));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_training_sessions_result_payload') THEN
        ALTER TABLE training_sessions
            ADD CONSTRAINT ck_training_sessions_result_payload CHECK (
                lifecycle <> 2 OR (
                    result_validity IS NOT NULL AND
                    active_duration_ms IS NOT NULL AND
                    valid_click_count IS NOT NULL AND
                    invalid_click_count IS NOT NULL AND
                    ((result_validity = 1 AND cardinality(invalid_reason_codes) = 0 AND ranking_scope IN (1, 2)) OR
                     (result_validity = 2 AND cardinality(invalid_reason_codes) > 0 AND ranking_scope IS NULL))));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_session_connectivity_events_sequence') THEN
        ALTER TABLE session_connectivity_events
            ADD CONSTRAINT ck_session_connectivity_events_sequence CHECK (sequence_number >= 0);
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_session_connectivity_events_state') THEN
        ALTER TABLE session_connectivity_events
            ADD CONSTRAINT ck_session_connectivity_events_state CHECK (state IN (1, 2));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_session_connectivity_events_elapsed') THEN
        ALTER TABLE session_connectivity_events
            ADD CONSTRAINT ck_session_connectivity_events_elapsed CHECK (elapsed_since_start_ms >= 0);
    END IF;
END;
$$;

CREATE INDEX IF NOT EXISTS ix_training_sessions_global_ranking
    ON training_sessions (exercise_type, end_condition_type, result_submitted_at_utc DESC)
    WHERE lifecycle = 2 AND result_validity = 1 AND ranking_scope = 1;
