namespace EsportsTraining.Application.EyeCare;

public sealed record EyeCareState(
    int IntervalMinutes,
    long AccumulatedTrainingMilliseconds,
    DateTimeOffset? RestUntilUtc,
    DateTimeOffset? TrainingEligibleAfterUtc,
    DateTimeOffset ServerTimeUtc)
{
    public bool IsRestRequired => RestUntilUtc is not null;
}

public enum UpdateEyeCareIntervalStatus
{
    Updated,
    RestInProgress
}

public sealed record UpdateEyeCareIntervalOutcome(UpdateEyeCareIntervalStatus Status, EyeCareState State);

public enum CompleteEyeCareRestStatus
{
    Completed,
    NotElapsed
}

public sealed record CompleteEyeCareRestOutcome(CompleteEyeCareRestStatus Status, EyeCareState State);

public interface IEyeCareRepository
{
    Task<EyeCareState> GetAsync(Guid accountId, CancellationToken cancellationToken);

    Task<CompleteEyeCareRestOutcome> CompleteRestAsync(Guid accountId, CancellationToken cancellationToken);

    Task<UpdateEyeCareIntervalOutcome> UpdateIntervalAsync(
        Guid accountId,
        int intervalMinutes,
        CancellationToken cancellationToken);

    Task<EyeCareState> RecordCompletedSessionAsync(
        Guid accountId,
        Guid sessionId,
        long activeTrainingMilliseconds,
        CancellationToken cancellationToken);

    Task<bool> IsRestRequiredAsync(Guid accountId, CancellationToken cancellationToken);

    Task<EyeCareState> RecordApplicationResumeAsync(
        Guid accountId, long closedDurationMilliseconds, CancellationToken cancellationToken);

    Task<EyeCareState> StartDeveloperRestPreviewAsync(Guid accountId, CancellationToken cancellationToken);

    Task<EyeCareState> ShortenDeveloperRestAsync(Guid accountId, CancellationToken cancellationToken);
}

public sealed class EyeCareService(IEyeCareRepository repository)
{
    public const int DefaultIntervalMinutes = 30;
    public const int MinimumIntervalMinutes = 15;
    public const int MaximumIntervalMinutes = 60;
    public const int RequiredRestMinutes = 5;
    public const long MillisecondsPerMinute = 60_000;

    public Task<EyeCareState> GetAsync(Guid accountId, CancellationToken cancellationToken) =>
        repository.GetAsync(accountId, cancellationToken);

    public Task<CompleteEyeCareRestOutcome> CompleteRestAsync(Guid accountId, CancellationToken cancellationToken) =>
        repository.CompleteRestAsync(accountId, cancellationToken);

    public Task<bool> IsRestRequiredAsync(Guid accountId, CancellationToken cancellationToken) =>
        repository.IsRestRequiredAsync(accountId, cancellationToken);

    public Task<EyeCareState> RecordApplicationResumeAsync(
        Guid accountId, long closedDurationMilliseconds, CancellationToken cancellationToken)
    {
        if (closedDurationMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(closedDurationMilliseconds));
        return repository.RecordApplicationResumeAsync(accountId, closedDurationMilliseconds, cancellationToken);
    }

    public Task<EyeCareState> StartDeveloperRestPreviewAsync(Guid accountId, CancellationToken cancellationToken) =>
        repository.StartDeveloperRestPreviewAsync(accountId, cancellationToken);

    public Task<EyeCareState> ShortenDeveloperRestAsync(Guid accountId, CancellationToken cancellationToken) =>
        repository.ShortenDeveloperRestAsync(accountId, cancellationToken);

    public Task<UpdateEyeCareIntervalOutcome> UpdateIntervalAsync(
        Guid accountId,
        int intervalMinutes,
        CancellationToken cancellationToken)
    {
        if (intervalMinutes < MinimumIntervalMinutes || intervalMinutes > MaximumIntervalMinutes)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalMinutes),
                $"The training interval must be between {MinimumIntervalMinutes} and {MaximumIntervalMinutes} minutes.");
        }

        return repository.UpdateIntervalAsync(accountId, intervalMinutes, cancellationToken);
    }

    public Task<EyeCareState> RecordCompletedSessionAsync(
        Guid accountId,
        Guid sessionId,
        long activeTrainingMilliseconds,
        CancellationToken cancellationToken)
    {
        if (activeTrainingMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(activeTrainingMilliseconds));
        return repository.RecordCompletedSessionAsync(
            accountId, sessionId, activeTrainingMilliseconds, cancellationToken);
    }
}
