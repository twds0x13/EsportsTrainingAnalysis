ALTER TABLE account_eye_care_state
    ADD COLUMN IF NOT EXISTS training_eligible_after_utc TIMESTAMPTZ NULL;

ALTER TABLE eye_care_session_contributions
    ADD COLUMN IF NOT EXISTS session_ended_at_utc TIMESTAMPTZ NULL;

UPDATE eye_care_session_contributions AS contribution
SET session_ended_at_utc = session.ended_at_utc
FROM training_sessions AS session
WHERE contribution.session_id = session.session_id
  AND contribution.session_ended_at_utc IS NULL;

ALTER TABLE eye_care_session_contributions
    ALTER COLUMN session_ended_at_utc SET NOT NULL;
