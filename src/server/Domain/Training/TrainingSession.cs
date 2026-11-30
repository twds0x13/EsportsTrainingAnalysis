using System.Text.Json;

namespace EsportsTraining.Domain.Training;

public sealed class TrainingSession
{
    private readonly List<ConnectivityLogEvent> _connectivityEvents = new();
    private readonly HashSet<Guid> _eventIds = new();

    private TrainingSession(
        Guid id,
        Guid ownerId,
        ExerciseType exerciseType,
        EndCondition endCondition,
        string configurationVersion,
        string configurationSnapshotJson,
        bool isStandardConfiguration,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc)
    {
        Id = id;
        OwnerId = ownerId;
        ExerciseType = exerciseType;
        EndCondition = endCondition;
        ConfigurationVersion = configurationVersion;
        ConfigurationSnapshotJson = configurationSnapshotJson;
        IsStandardConfiguration = isStandardConfiguration;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
        Lifecycle = SessionLifecycle.InProgress;
        SyncStatus = SyncStatus.NotQueued;
    }

    public Guid Id { get; }

    public Guid OwnerId { get; }

    public ExerciseType ExerciseType { get; }

    public EndCondition EndCondition { get; }

    public string ConfigurationVersion { get; }

    public string ConfigurationSnapshotJson { get; }

    public bool IsStandardConfiguration { get; }

    public DateTimeOffset CreatedAtUtc { get; }

    public DateTimeOffset ExpiresAtUtc { get; }

    public SessionLifecycle Lifecycle { get; private set; }

    public DateTimeOffset? StartedAtUtc { get; private set; }

    public DateTimeOffset? EndedAtUtc { get; private set; }

    public DateTimeOffset? ResultSubmittedAtUtc { get; private set; }

    public long? ActiveDurationMs { get; private set; }

    public ResultValidity? ResultValidity { get; private set; }

    public IReadOnlyList<InvalidReasonCode> InvalidReasonCodes { get; private set; } =
        Array.Empty<InvalidReasonCode>();

    public RankingScope? RankingScope { get; private set; }

    public SyncStatus SyncStatus { get; private set; }

    public TrainingMetrics? Metrics { get; private set; }

    public bool ConnectivityLogComplete { get; private set; }

    public bool HadConnectivityLoss => _connectivityEvents.Any(
        item => item.State == ConnectivityState.Disconnected);

    public IReadOnlyList<ConnectivityLogEvent> ConnectivityEvents => _connectivityEvents;

    public static TrainingSession Create(
        Guid id,
        Guid ownerId,
        ExerciseType exerciseType,
        EndCondition endCondition,
        string configurationVersion,
        string configurationSnapshotJson,
        bool isStandardConfiguration,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Session ID must not be empty.", nameof(id));
        }

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID must not be empty.", nameof(ownerId));
        }

        if (!Enum.IsDefined(exerciseType))
        {
            throw new ArgumentOutOfRangeException(nameof(exerciseType));
        }

        ArgumentNullException.ThrowIfNull(endCondition);

        if (string.IsNullOrWhiteSpace(configurationVersion))
        {
            throw new ArgumentException(
                "Configuration version must not be empty.",
                nameof(configurationVersion));
        }

        ValidateConfigurationSnapshot(configurationSnapshotJson);

        var createdUtc = createdAtUtc.ToUniversalTime();
        return new TrainingSession(
            id,
            ownerId,
            exerciseType,
            endCondition,
            configurationVersion,
            configurationSnapshotJson,
            isStandardConfiguration,
            createdUtc,
            createdUtc.AddDays(30));
    }

    public void AppendConnectivityEvents(IEnumerable<ConnectivityLogEvent> events, DateTimeOffset receivedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(events);
        EnsureNotExpired(receivedAtUtc);

        if (Lifecycle == SessionLifecycle.Expired)
        {
            throw new InvalidOperationException("Expired sessions cannot accept connectivity events.");
        }

        var batch = events.ToArray();
        var localIds = new HashSet<Guid>();
        var localSequences = new HashSet<long>();
        foreach (var item in batch)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (!localIds.Add(item.EventId) || !localSequences.Add(item.Sequence))
            {
                throw new InvalidOperationException("A connectivity batch cannot repeat an event ID or sequence.");
            }

            var existingIdIndex = _connectivityEvents.FindIndex(existing => existing.EventId == item.EventId);
            if (existingIdIndex >= 0)
            {
                var existing = _connectivityEvents[existingIdIndex];
                if (!SameEvent(existing, item))
                {
                    throw new InvalidOperationException("An event ID cannot be reused for different content.");
                }
            }

            var existingSequence = _connectivityEvents.FirstOrDefault(existing => existing.Sequence == item.Sequence);
            if (existingSequence is not null && !SameEvent(existingSequence, item))
            {
                throw new InvalidOperationException("An event sequence cannot be reused for different content.");
            }
        }

        foreach (var item in batch.OrderBy(item => item.Sequence))
        {
            if (_eventIds.Add(item.EventId))
            {
                _connectivityEvents.Add(item);
            }
        }

        _connectivityEvents.Sort((left, right) => left.Sequence.CompareTo(right.Sequence));
    }

    public bool ExpireIfDue(DateTimeOffset nowUtc)
    {
        if (Lifecycle != SessionLifecycle.InProgress || nowUtc.ToUniversalTime() < ExpiresAtUtc)
        {
            return false;
        }

        Lifecycle = SessionLifecycle.Expired;
        return true;
    }

    public void Complete(
        TrainingResult result,
        bool connectivityLogComplete,
        DateTimeOffset submittedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(result);
        EnsureNotExpired(submittedAtUtc);

        if (Lifecycle != SessionLifecycle.InProgress)
        {
            throw new InvalidOperationException("Only an in-progress session can be completed.");
        }

        if (submittedAtUtc.ToUniversalTime() < CreatedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(submittedAtUtc));
        }

        if (result.StartedAtUtc < CreatedAtUtc ||
            result.EndedAtUtc > submittedAtUtc.ToUniversalTime() ||
            result.EndedAtUtc >= ExpiresAtUtc)
        {
            throw new ArgumentException(
                "Result timestamps must fall within the created, submitted, and expiration boundaries.",
                nameof(result));
        }

        ExerciseMetricContract.Validate(ExerciseType, result.Metrics);

        var invalidReasons = new List<InvalidReasonCode>();
        if (result.PauseOccurred)
        {
            invalidReasons.Add(InvalidReasonCode.Paused);
        }

        if (invalidReasons.Count == 0 &&
            EndCondition.Type == EndConditionType.TargetCount &&
            result.Metrics.ValidClickCount < EndCondition.Value)
        {
            throw new ArgumentException(
                "A target-count session cannot complete before its valid-click target is reached.",
                nameof(result));
        }

        if (!IsConnectivityLogComplete(connectivityLogComplete, result))
        {
            invalidReasons.Add(InvalidReasonCode.ConnectivityLogIncomplete);
        }

        StartedAtUtc = result.StartedAtUtc;
        EndedAtUtc = result.EndedAtUtc;
        ActiveDurationMs = result.Metrics.ActiveDurationMs;
        Metrics = result.Metrics;
        ConnectivityLogComplete = IsConnectivityLogComplete(connectivityLogComplete, result);
        InvalidReasonCodes = invalidReasons.AsReadOnly();
        var validity = invalidReasons.Count == 0
            ? EsportsTraining.Domain.Training.ResultValidity.Valid
            : EsportsTraining.Domain.Training.ResultValidity.Invalid;
        ResultValidity = validity;
        RankingScope = validity == EsportsTraining.Domain.Training.ResultValidity.Invalid
            ? null
            : IsStandardConfiguration && !HadConnectivityLoss
                ? EsportsTraining.Domain.Training.RankingScope.GlobalEligible
                : EsportsTraining.Domain.Training.RankingScope.LocalOnly;
        ResultSubmittedAtUtc = submittedAtUtc.ToUniversalTime();
        Lifecycle = SessionLifecycle.Completed;
        SyncStatus = SyncStatus.Uploaded;
    }

    public void MarkSyncFailed()
    {
        if (Lifecycle != SessionLifecycle.Completed)
        {
            throw new InvalidOperationException("Only completed sessions can have result sync failures.");
        }

        SyncStatus = SyncStatus.Failed;
    }

    public void MarkSyncPending()
    {
        if (Lifecycle != SessionLifecycle.Completed || SyncStatus == SyncStatus.Uploaded)
        {
            throw new InvalidOperationException("Only unsynced completed sessions can be pending.");
        }

        SyncStatus = SyncStatus.Pending;
    }

    private void EnsureNotExpired(DateTimeOffset nowUtc)
    {
        if (nowUtc.ToUniversalTime() >= ExpiresAtUtc)
        {
            throw new InvalidOperationException("The session has expired.");
        }
    }

    private bool IsConnectivityLogComplete(bool clientReportedComplete, TrainingResult result)
    {
        if (!clientReportedComplete || _connectivityEvents.Count == 0)
        {
            return false;
        }

        if (_connectivityEvents[0].Sequence != 0 ||
            _connectivityEvents[0].State != ConnectivityState.Connected ||
            _connectivityEvents[^1].State != ConnectivityState.Connected)
        {
            return false;
        }

        for (var index = 1; index < _connectivityEvents.Count; index++)
        {
            var previous = _connectivityEvents[index - 1];
            var current = _connectivityEvents[index];
            if (current.Sequence != index ||
                current.ElapsedSinceSessionStartMs < previous.ElapsedSinceSessionStartMs ||
                current.State == previous.State)
            {
                return false;
            }
        }

        var elapsedDurationMs = (long)(result.EndedAtUtc - result.StartedAtUtc).TotalMilliseconds;
        return _connectivityEvents.All(item => item.ElapsedSinceSessionStartMs <= elapsedDurationMs);
    }

    private static bool SameEvent(ConnectivityLogEvent left, ConnectivityLogEvent right) =>
        left.EventId == right.EventId &&
        left.Sequence == right.Sequence &&
        left.State == right.State &&
        left.ElapsedSinceSessionStartMs == right.ElapsedSinceSessionStartMs &&
        left.ObservedAtUtc == right.ObservedAtUtc;

    private static void ValidateConfigurationSnapshot(string snapshotJson)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson))
        {
            throw new ArgumentException("Configuration snapshot must be a JSON object.", nameof(snapshotJson));
        }

        try
        {
            using var document = JsonDocument.Parse(snapshotJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException(
                    "Configuration snapshot must be a JSON object.",
                    nameof(snapshotJson));
            }
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("Configuration snapshot must be valid JSON.", nameof(snapshotJson), exception);
        }
    }
}
