namespace EsportsTraining.Domain.Training;

public sealed class TrainingMetrics
{
    public TrainingMetrics(
        long validClickCount,
        long invalidClickCount,
        long activeDurationMs,
        IReadOnlyDictionary<string, decimal>? exerciseMetrics = null)
    {
        if (validClickCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(validClickCount));
        }

        if (invalidClickCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(invalidClickCount));
        }

        if (activeDurationMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(activeDurationMs));
        }

        ValidClickCount = validClickCount;
        InvalidClickCount = invalidClickCount;
        ActiveDurationMs = activeDurationMs;
        ExerciseMetrics = exerciseMetrics is null
            ? new Dictionary<string, decimal>()
            : exerciseMetrics.ToDictionary(
                item => item.Key,
                item => item.Value,
                StringComparer.Ordinal);
    }

    public long ValidClickCount { get; }

    public long InvalidClickCount { get; }

    public long TotalClickCount => checked(ValidClickCount + InvalidClickCount);

    public long ActiveDurationMs { get; }

    public decimal AllClicksPerMinute => ActiveDurationMs == 0
        ? 0m
        : TotalClickCount * 60000m / ActiveDurationMs;

    public decimal ValidClicksPerMinute => ActiveDurationMs == 0
        ? 0m
        : ValidClickCount * 60000m / ActiveDurationMs;

    public decimal ValidClickRate => TotalClickCount == 0
        ? 0m
        : ValidClickCount / (decimal)TotalClickCount;

    public IReadOnlyDictionary<string, decimal> ExerciseMetrics { get; }
}
