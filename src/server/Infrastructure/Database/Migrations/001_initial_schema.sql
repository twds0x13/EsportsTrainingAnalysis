CREATE TABLE IF NOT EXISTS training_sessions (
    session_id UUID PRIMARY KEY,
    owner_id TEXT NOT NULL,
    exercise_type SMALLINT NOT NULL,
    end_condition_type SMALLINT NOT NULL,
    end_condition_value INTEGER NOT NULL,
    configuration_version TEXT NOT NULL,
    configuration_snapshot_json JSONB NOT NULL,
    is_standard_configuration BOOLEAN NOT NULL,
    lifecycle SMALLINT NOT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL,
    expires_at_utc TIMESTAMPTZ NOT NULL,
    started_at_utc TIMESTAMPTZ NULL,
    ended_at_utc TIMESTAMPTZ NULL,
    result_submitted_at_utc TIMESTAMPTZ NULL,
    active_duration_ms BIGINT NULL,
    result_validity SMALLINT NULL,
    invalid_reason_codes SMALLINT[] NOT NULL DEFAULT ARRAY[]::SMALLINT[],
    ranking_scope SMALLINT NULL,
    sync_status SMALLINT NOT NULL,
    connectivity_log_complete BOOLEAN NOT NULL DEFAULT FALSE,
    create_fingerprint TEXT NOT NULL,
    result_fingerprint TEXT NULL,
    valid_click_count BIGINT NULL,
    invalid_click_count BIGINT NULL,
    exercise_metrics_json JSONB NULL,
    CONSTRAINT ck_training_sessions_owner_id CHECK (length(owner_id) > 0),
    CONSTRAINT ck_training_sessions_lifecycle CHECK (lifecycle BETWEEN 1 AND 3),
    CONSTRAINT ck_training_sessions_result_validity CHECK (result_validity IS NULL OR result_validity IN (1, 2)),
    CONSTRAINT ck_training_sessions_sync_status CHECK (sync_status BETWEEN 1 AND 4),
    CONSTRAINT ck_training_sessions_durations CHECK (
        (active_duration_ms IS NULL OR active_duration_ms >= 0) AND
        (valid_click_count IS NULL OR valid_click_count >= 0) AND
        (invalid_click_count IS NULL OR invalid_click_count >= 0)),
    CONSTRAINT ck_training_sessions_completion CHECK (
        (lifecycle = 1 AND ended_at_utc IS NULL AND result_submitted_at_utc IS NULL) OR
        (lifecycle = 2 AND ended_at_utc IS NOT NULL AND result_submitted_at_utc IS NOT NULL) OR
        (lifecycle = 3 AND result_submitted_at_utc IS NULL)),
    CONSTRAINT ck_training_sessions_result_payload CHECK (
        lifecycle <> 2 OR (
            result_validity IS NOT NULL AND
            active_duration_ms IS NOT NULL AND
            valid_click_count IS NOT NULL AND
            invalid_click_count IS NOT NULL AND
            ((result_validity = 1 AND cardinality(invalid_reason_codes) = 0 AND ranking_scope IN (1, 2)) OR
             (result_validity = 2 AND cardinality(invalid_reason_codes) > 0 AND ranking_scope IS NULL))))
);

CREATE INDEX IF NOT EXISTS ix_training_sessions_owner_history
    ON training_sessions (owner_id, result_submitted_at_utc DESC, session_id DESC)
    WHERE lifecycle = 2;

CREATE INDEX IF NOT EXISTS ix_training_sessions_global_ranking
    ON training_sessions (exercise_type, end_condition_type, result_submitted_at_utc DESC)
    WHERE lifecycle = 2 AND result_validity = 1 AND ranking_scope = 1;

CREATE TABLE IF NOT EXISTS session_connectivity_events (
    session_id UUID NOT NULL REFERENCES training_sessions(session_id) ON DELETE CASCADE,
    event_id UUID NOT NULL,
    sequence_number BIGINT NOT NULL,
    state SMALLINT NOT NULL,
    elapsed_since_start_ms BIGINT NOT NULL,
    observed_at_utc TIMESTAMPTZ NOT NULL,
    PRIMARY KEY (session_id, event_id),
    UNIQUE (session_id, sequence_number),
    CONSTRAINT ck_session_connectivity_events_sequence CHECK (sequence_number >= 0),
    CONSTRAINT ck_session_connectivity_events_state CHECK (state IN (1, 2)),
    CONSTRAINT ck_session_connectivity_events_elapsed CHECK (elapsed_since_start_ms >= 0)
);
