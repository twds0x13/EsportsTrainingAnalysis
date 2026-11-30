CREATE INDEX ix_training_sessions_global_configuration_ranking
    ON training_sessions (exercise_type, end_condition_type, configuration_version,
                          result_submitted_at_utc, session_id)
    WHERE lifecycle = 2 AND result_validity = 1 AND ranking_scope = 1
          AND is_standard_configuration = TRUE;
