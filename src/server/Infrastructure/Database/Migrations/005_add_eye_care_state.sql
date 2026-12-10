CREATE TABLE account_eye_care_state (
    account_id UUID PRIMARY KEY REFERENCES accounts (account_id) ON DELETE CASCADE,
    interval_minutes SMALLINT NOT NULL DEFAULT 30,
    accumulated_training_ms BIGINT NOT NULL DEFAULT 0,
    rest_until_utc TIMESTAMPTZ NULL,
    CONSTRAINT ck_account_eye_care_interval CHECK (interval_minutes BETWEEN 15 AND 60),
    CONSTRAINT ck_account_eye_care_accumulated CHECK (accumulated_training_ms >= 0)
);

CREATE TABLE eye_care_session_contributions (
    session_id UUID PRIMARY KEY REFERENCES training_sessions (session_id) ON DELETE CASCADE,
    account_id UUID NOT NULL REFERENCES accounts (account_id) ON DELETE CASCADE,
    active_training_ms BIGINT NOT NULL,
    recorded_at_utc TIMESTAMPTZ NOT NULL,
    CONSTRAINT ck_eye_care_contribution_duration CHECK (active_training_ms >= 0)
);

CREATE INDEX ix_eye_care_session_contributions_account
    ON eye_care_session_contributions (account_id, recorded_at_utc DESC);
