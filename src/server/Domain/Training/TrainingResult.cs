namespace EsportsTraining.Domain.Training;

public sealed class TrainingResult
{
    public TrainingResult(
        DateTimeOffset startedAtUtc,
        DateTimeOffset endedAtUtc,
        TrainingMetrics metrics,
        bool pauseOccurred)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        var start = startedAtUtc.ToUniversalTime();
        var end = endedAtUtc.ToUniversalTime();
        if (end < start)
        {
            throw new ArgumentException("Session end time must not precede its start time.", nameof(endedAtUtc));
        }

        var elapsedMs = (end - start).TotalMilliseconds;
        if (metrics.ActiveDurationMs > elapsedMs)
        {
            throw new ArgumentException("Active duration cannot exceed elapsed session time.", nameof(metrics));
        }

        StartedAtUtc = start;
        EndedAtUtc = end;
        Metrics = metrics;
        PauseOccurred = pauseOccurred;
    }

    public DateTimeOffset StartedAtUtc { get; }

    public DateTimeOffset EndedAtUtc { get; }

    public TrainingMetrics Metrics { get; }

    public bool PauseOccurred { get; }
}
