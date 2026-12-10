using EsportsTraining.Application.Leaderboards;
using EsportsTraining.Domain.Training;
using Npgsql;

namespace EsportsTraining.Infrastructure.Leaderboards;

public sealed class PostgreSqlLeaderboardRepository(NpgsqlDataSource dataSource) : ILeaderboardRepository
{
    public async Task<IReadOnlyList<LeaderboardRow>> GetAsync(LeaderboardQuery query, CancellationToken cancellationToken)
    {
        if (query.PageSize is < 1 or > 100 ||
            !LeaderboardMetricRules.Supports(query.Metric, query.ExerciseType, query.EndConditionType))
        {
            throw new ArgumentException("Unsupported leaderboard query.", nameof(query));
        }
        var expression = ScoreExpression(query.Metric);
        var descending = LeaderboardMetricRules.Descending(query.Metric);
        var direction = descending ? "DESC" : "ASC";
        var comparison = descending ? "<" : ">";
        var after = query.After is null ? string.Empty : $"""
            WHERE score {comparison} @after_score::numeric OR
                  (score = @after_score::numeric AND
                   (result_submitted_at_utc, session_id) > (@after_submitted, @after_session))
            """;
        var maximum = query.Metric is LeaderboardMetric.ValidClickRate or LeaderboardMetric.CrosshairCoverageRate
            ? "1" : "79228162514264337593543950335";
        // SQL fragments are selected only from server-owned metric definitions; user values are parameters.
        await using var command = dataSource.CreateCommand($"""
            WITH eligible AS (
                SELECT s.session_id, s.owner_id, s.end_condition_value, s.result_submitted_at_utc,
                       {expression} AS score
                FROM training_sessions AS s
                WHERE s.lifecycle = 2 AND s.result_validity = 1 AND s.ranking_scope = 1
                  AND s.is_standard_configuration = TRUE
                  AND s.exercise_type = @exercise AND s.end_condition_type = @end_condition
                  AND s.configuration_version = @configuration_version
            ), ranked AS (
                SELECT *, RANK() OVER (ORDER BY score {direction}) AS rank
                FROM eligible WHERE score BETWEEN 0 AND {maximum}
            )
            SELECT r.rank, a.nickname, r.score, r.session_id, r.end_condition_value, r.result_submitted_at_utc, r.score::text AS exact_score
            FROM ranked AS r
            JOIN accounts AS a ON a.account_id = r.owner_id
            {after}
            ORDER BY r.score {direction}, r.result_submitted_at_utc ASC, r.session_id ASC
            LIMIT @limit;
            """);
        command.Parameters.AddWithValue("exercise", (short)query.ExerciseType);
        command.Parameters.AddWithValue("end_condition", (short)query.EndConditionType);
        command.Parameters.AddWithValue("configuration_version", query.ConfigurationVersion);
        command.Parameters.AddWithValue("limit", query.PageSize + 1);
        if (query.After is not null)
        {
            command.Parameters.AddWithValue("after_score", query.After.Score);
            command.Parameters.AddWithValue("after_submitted", query.After.SubmittedAtUtc);
            command.Parameters.AddWithValue("after_session", query.After.SessionId);
        }
        var rows = new List<LeaderboardRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new LeaderboardRow(new LeaderboardEntry(reader.GetInt64(0), reader.GetString(1), reader.GetDecimal(2),
                reader.GetGuid(3), reader.GetInt32(4), reader.GetFieldValue<DateTimeOffset>(5)), reader.GetString(6)));
        }
        return rows;
    }

    private static string ScoreExpression(LeaderboardMetric metric) => metric switch
    {
        LeaderboardMetric.TargetCount => "s.valid_click_count::numeric",
        LeaderboardMetric.ActiveDurationMs => "s.active_duration_ms::numeric",
        LeaderboardMetric.AllClicksPerMinute => "CASE WHEN s.active_duration_ms = 0 THEN 0 ELSE (s.valid_click_count::numeric + s.invalid_click_count::numeric) * 60000 / s.active_duration_ms END",
        LeaderboardMetric.ValidClicksPerMinute => "CASE WHEN s.active_duration_ms = 0 THEN 0 ELSE s.valid_click_count::numeric * 60000 / s.active_duration_ms END",
        LeaderboardMetric.ValidClickRate => "CASE WHEN s.valid_click_count::numeric + s.invalid_click_count::numeric = 0 THEN 0 ELSE s.valid_click_count::numeric / (s.valid_click_count::numeric + s.invalid_click_count::numeric) END",
        LeaderboardMetric.AverageClickIntervalMs => JsonScore(ExerciseMetricContract.AverageClickIntervalMs),
        LeaderboardMetric.CrosshairCoverageRate => JsonScore(ExerciseMetricContract.CrosshairCoverageRate),
        LeaderboardMetric.AverageReactionTimeMs => JsonScore(ExerciseMetricContract.AverageReactionTimeMs),
        LeaderboardMetric.FastestReactionTimeMs => JsonScore(ExerciseMetricContract.FastestReactionTimeMs),
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private static string JsonScore(string key) => $"CASE WHEN jsonb_typeof(s.exercise_metrics_json -> '{key}') = 'number' THEN (s.exercise_metrics_json ->> '{key}')::numeric END";
}
