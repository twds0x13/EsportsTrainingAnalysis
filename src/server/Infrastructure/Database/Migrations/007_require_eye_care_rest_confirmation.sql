UPDATE account_eye_care_state
SET accumulated_training_ms = 0, rest_until_utc = NULL
WHERE rest_until_utc IS NOT NULL AND rest_until_utc <= clock_timestamp();
