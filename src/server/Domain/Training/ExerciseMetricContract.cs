namespace EsportsTraining.Domain.Training;

public static class ExerciseMetricContract
{
    public const string AverageClickIntervalMs = "averageClickIntervalMs";
    public const string CrosshairCoverageRate = "crosshairCoverageRate";
    public const string AverageReactionTimeMs = "averageReactionTimeMs";
    public const string FastestReactionTimeMs = "fastestReactionTimeMs";

    public static void Validate(ExerciseType exerciseType, TrainingMetrics metrics)
    {
        foreach (var (name, value) in metrics.ExerciseMetrics)
        {
            var owner = name switch
            {
                AverageClickIntervalMs => ExerciseType.FixedTarget,
                CrosshairCoverageRate => ExerciseType.MovingTarget,
                AverageReactionTimeMs or FastestReactionTimeMs => ExerciseType.ReactionTarget,
                _ => (ExerciseType?)null
            };
            // Additional numeric fields may be collected by future clients; only named contract fields rank.
            if (owner is null)
            {
                continue;
            }
            if (owner != exerciseType)
            {
                throw new ArgumentException($"Metric '{name}' is not applicable to {exerciseType}.");
            }
            var maximum = name == CrosshairCoverageRate ? 1m : long.MaxValue;
            if (value < 0 || value > maximum)
            {
                throw new ArgumentException($"Metric '{name}' must be between 0 and {maximum}.");
            }
            if (name == AverageClickIntervalMs && metrics.ValidClickCount < 2)
            {
                throw new ArgumentException("Average click interval requires at least two valid clicks; omit it otherwise.");
            }
            if (name is AverageReactionTimeMs or FastestReactionTimeMs && metrics.ValidClickCount == 0)
            {
                throw new ArgumentException("Reaction times require at least one valid click; omit them otherwise.");
            }
        }
        var hasAverage = metrics.ExerciseMetrics.TryGetValue(AverageReactionTimeMs, out var average);
        var hasFastest = metrics.ExerciseMetrics.TryGetValue(FastestReactionTimeMs, out var fastest);
        if (hasAverage != hasFastest || (hasAverage && fastest > average))
        {
            throw new ArgumentException("Reaction times must include both average and fastest values, with fastest no greater than average.");
        }
    }
}
