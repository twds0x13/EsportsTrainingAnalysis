namespace EsportsTraining.Domain.Training;

public enum ExerciseType
{
    FixedTarget = 1,
    MovingTarget = 2,
    ReactionTarget = 3
}

public enum EndConditionType
{
    Countdown = 1,
    TargetCount = 2
}

public enum SessionLifecycle
{
    InProgress = 1,
    Completed = 2,
    Expired = 3
}

public enum ResultValidity
{
    Valid = 1,
    Invalid = 2
}

public enum InvalidReasonCode
{
    Paused = 1,
    ConnectivityLogIncomplete = 2
}

public enum RankingScope
{
    GlobalEligible = 1,
    LocalOnly = 2
}

public enum SyncStatus
{
    NotQueued = 1,
    Pending = 2,
    Uploaded = 3,
    Failed = 4
}

public enum ConnectivityState
{
    Connected = 1,
    Disconnected = 2
}
