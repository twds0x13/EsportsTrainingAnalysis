using EsportsTraining.Domain.Training;

namespace EsportsTraining.Application.Training;

public enum CreateSessionStatus
{
    Created,
    Replayed,
    Expired,
    Conflict,
    EyeCareRestRequired
}

public sealed record CreateSessionOutcome(CreateSessionStatus Status, SessionHistoryItem? Session);

public enum AppendConnectivityStatus
{
    Appended,
    Replayed,
    Completed,
    NotFound,
    Expired,
    Conflict
}

public sealed record AppendConnectivityOutcome(
    AppendConnectivityStatus Status,
    int AcceptedEventCount);

public enum CompleteSessionStatus
{
    Completed,
    Replayed,
    NotFound,
    Expired,
    Conflict
}

public sealed record CompleteSessionOutcome(
    CompleteSessionStatus Status,
    SessionHistoryItem? Session);

public sealed record SessionHistoryItem(
    Guid SessionId,
    string ExerciseType,
    string EndConditionType,
    int EndConditionValue,
    string ConfigurationVersion,
    string ConfigurationSnapshotJson,
    string Lifecycle,
    string? ResultValidity,
    IReadOnlyList<string> InvalidReasonCodes,
    string? RankingScope,
    string SyncStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? EndedAtUtc,
    DateTimeOffset? ResultSubmittedAtUtc,
    long? ActiveDurationMs,
    long? ValidClickCount,
    long? InvalidClickCount,
    string? ExerciseMetricsJson);

public interface ITrainingSessionRepository
{
    Task<CreateSessionOutcome> CreateAsync(
        TrainingSession session,
        string requestFingerprint,
        CancellationToken cancellationToken);

    Task<AppendConnectivityOutcome> AppendConnectivityEventsAsync(
        Guid sessionId,
        Guid ownerId,
        IReadOnlyList<ConnectivityLogEvent> events,
        DateTimeOffset receivedAtUtc,
        CancellationToken cancellationToken);

    Task<CompleteSessionOutcome> CompleteAsync(
        Guid sessionId,
        Guid ownerId,
        TrainingResult result,
        bool connectivityLogComplete,
        string requestFingerprint,
        DateTimeOffset submittedAtUtc,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionHistoryItem>> GetHistoryAsync(
        Guid ownerId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int pageSize,
        DateTimeOffset? beforeSubmittedAtUtc,
        Guid? beforeSessionId,
        CancellationToken cancellationToken);

    Task<SessionHistoryItem?> GetByIdAsync(
        Guid sessionId,
        Guid ownerId,
        CancellationToken cancellationToken);
}
