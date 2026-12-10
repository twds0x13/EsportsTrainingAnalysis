namespace EsportsTraining.Domain.Training;

public enum LeaderboardMetric
{
    TargetCount = 1,
    ActiveDurationMs,
    AllClicksPerMinute,
    ValidClicksPerMinute,
    ValidClickRate,
    AverageClickIntervalMs,
    CrosshairCoverageRate,
    AverageReactionTimeMs,
    FastestReactionTimeMs
}

public static class LeaderboardMetricRules
{
    public static bool Supports(LeaderboardMetric metric, ExerciseType exercise, EndConditionType endCondition) =>
        Enum.IsDefined(exercise) && Enum.IsDefined(endCondition) && metric switch
        {
            LeaderboardMetric.TargetCount => endCondition == EndConditionType.Countdown,
            LeaderboardMetric.ActiveDurationMs => endCondition == EndConditionType.TargetCount,
            LeaderboardMetric.AllClicksPerMinute or LeaderboardMetric.ValidClicksPerMinute or LeaderboardMetric.ValidClickRate => true,
            LeaderboardMetric.AverageClickIntervalMs => exercise == ExerciseType.FixedTarget,
            LeaderboardMetric.CrosshairCoverageRate => exercise == ExerciseType.MovingTarget,
            LeaderboardMetric.AverageReactionTimeMs or LeaderboardMetric.FastestReactionTimeMs => exercise == ExerciseType.ReactionTarget,
            _ => false
        };

    public static bool Descending(LeaderboardMetric metric) => metric switch
    {
        LeaderboardMetric.TargetCount or LeaderboardMetric.AllClicksPerMinute or
            LeaderboardMetric.ValidClicksPerMinute or LeaderboardMetric.ValidClickRate or
            LeaderboardMetric.CrosshairCoverageRate => true,
        LeaderboardMetric.ActiveDurationMs or LeaderboardMetric.AverageClickIntervalMs or
            LeaderboardMetric.AverageReactionTimeMs or LeaderboardMetric.FastestReactionTimeMs => false,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };
}
