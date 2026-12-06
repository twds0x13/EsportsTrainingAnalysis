using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EsportsTraining.Client.Networking
{
    public sealed class CreateSessionRequest
    {
        [JsonProperty("sessionId")] public Guid SessionId { get; set; }
        [JsonProperty("exerciseType")] public string ExerciseType { get; set; }
        [JsonProperty("endConditionType")] public string EndConditionType { get; set; }
        [JsonProperty("endConditionValue")] public int EndConditionValue { get; set; }
        [JsonProperty("standardConfigurationVersion", NullValueHandling = NullValueHandling.Ignore)] public string StandardConfigurationVersion { get; set; }
        [JsonProperty("customConfigurationSnapshot", NullValueHandling = NullValueHandling.Ignore)] public JObject CustomConfigurationSnapshot { get; set; }
    }

    public sealed class ConnectivityLogEventRequest
    {
        [JsonProperty("eventId")] public Guid EventId { get; set; }
        [JsonProperty("sequence")] public long Sequence { get; set; }
        [JsonProperty("state")] public int State { get; set; }
        [JsonProperty("elapsedSinceSessionStartMs")] public long ElapsedSinceSessionStartMs { get; set; }
        [JsonProperty("observedAtUtc")] public DateTimeOffset ObservedAtUtc { get; set; }
    }

    public sealed class ConnectivityLogBatchRequest
    {
        [JsonProperty("events")] public List<ConnectivityLogEventRequest> Events { get; set; } = new List<ConnectivityLogEventRequest>();
    }

    public sealed class SubmitSessionResultRequest
    {
        [JsonProperty("protocolVersion")] public string ProtocolVersion { get; set; } = "1";
        [JsonProperty("startedAtUtc")] public DateTimeOffset StartedAtUtc { get; set; }
        [JsonProperty("endedAtUtc")] public DateTimeOffset EndedAtUtc { get; set; }
        [JsonProperty("activeDurationMs")] public long ActiveDurationMs { get; set; }
        [JsonProperty("validClickCount")] public long ValidClickCount { get; set; }
        [JsonProperty("invalidClickCount")] public long InvalidClickCount { get; set; }
        [JsonProperty("pauseOccurred")] public bool PauseOccurred { get; set; }
        [JsonProperty("connectivityLogComplete")] public bool ConnectivityLogComplete { get; set; }
        [JsonProperty("exerciseMetrics")] public Dictionary<string, decimal> ExerciseMetrics { get; set; } = new Dictionary<string, decimal>();
        [JsonProperty("connectivityEvents")] public List<ConnectivityLogEventRequest> ConnectivityEvents { get; set; } = new List<ConnectivityLogEventRequest>();
    }

    public sealed class TrainingConfigurationResponse
    {
        [JsonProperty("exerciseType")] public string ExerciseType { get; set; }
        [JsonProperty("version")] public string Version { get; set; }
        [JsonProperty("endConditionType")] public string EndConditionType { get; set; }
        [JsonProperty("endConditionValue")] public int EndConditionValue { get; set; }
        [JsonProperty("snapshot")] public JObject Snapshot { get; set; } = new JObject();
    }

    public sealed class SessionHistoryResponse
    {
        [JsonProperty("sessionId")] public Guid SessionId { get; set; }
        [JsonProperty("exerciseType")] public string ExerciseType { get; set; }
        [JsonProperty("endConditionType")] public string EndConditionType { get; set; }
        [JsonProperty("endConditionValue")] public int EndConditionValue { get; set; }
        [JsonProperty("configurationVersion")] public string ConfigurationVersion { get; set; }
        [JsonProperty("configurationSnapshot")] public JObject ConfigurationSnapshot { get; set; } = new JObject();
        [JsonProperty("lifecycle")] public string Lifecycle { get; set; }
        [JsonProperty("resultValidity")] public string ResultValidity { get; set; }
        [JsonProperty("invalidReasonCodes")] public List<string> InvalidReasonCodes { get; set; } = new List<string>();
        [JsonProperty("rankingScope")] public string RankingScope { get; set; }
        [JsonProperty("syncStatus")] public string SyncStatus { get; set; }
        [JsonProperty("createdAtUtc")] public DateTimeOffset CreatedAtUtc { get; set; }
        [JsonProperty("expiresAtUtc")] public DateTimeOffset ExpiresAtUtc { get; set; }
        [JsonProperty("startedAtUtc")] public DateTimeOffset? StartedAtUtc { get; set; }
        [JsonProperty("endedAtUtc")] public DateTimeOffset? EndedAtUtc { get; set; }
        [JsonProperty("resultSubmittedAtUtc")] public DateTimeOffset? ResultSubmittedAtUtc { get; set; }
        [JsonProperty("activeDurationMs")] public long? ActiveDurationMs { get; set; }
        [JsonProperty("validClickCount")] public long? ValidClickCount { get; set; }
        [JsonProperty("invalidClickCount")] public long? InvalidClickCount { get; set; }
        [JsonProperty("exerciseMetrics")] public Dictionary<string, decimal> ExerciseMetrics { get; set; }
    }

    public sealed class AccountResponse
    {
        [JsonProperty("nickname")] public string Nickname { get; set; }
        [JsonProperty("nicknameUpdatedAtUtc")] public DateTimeOffset? NicknameUpdatedAtUtc { get; set; }
    }
    public sealed class EyeCareResponse
    {
        [JsonProperty("intervalMinutes")] public int IntervalMinutes { get; set; }
        [JsonProperty("accumulatedTrainingMilliseconds")] public long AccumulatedTrainingMilliseconds { get; set; }
        [JsonProperty("restUntilUtc")] public DateTimeOffset? RestUntilUtc { get; set; }
        [JsonProperty("trainingEligibleAfterUtc")] public DateTimeOffset? TrainingEligibleAfterUtc { get; set; }
        [JsonProperty("serverTimeUtc")] public DateTimeOffset ServerTimeUtc { get; set; }
        [JsonProperty("isRestRequired")] public bool IsRestRequired { get; set; }
    }
    public sealed class ConnectivityAck { [JsonProperty("acceptedEventCount")] public int AcceptedEventCount { get; set; } }
    public sealed class LeaderboardEntry
    {
        [JsonProperty("rank")] public long Rank { get; set; }
        [JsonProperty("nickname")] public string Nickname { get; set; }
        [JsonProperty("score")] public decimal Score { get; set; }
        [JsonProperty("sessionId")] public Guid SessionId { get; set; }
        [JsonProperty("resultSubmittedAtUtc")] public DateTimeOffset ResultSubmittedAtUtc { get; set; }
    }
    public sealed class LeaderboardPage
    {
        [JsonProperty("sortDirection")] public string SortDirection { get; set; }
        [JsonProperty("items")] public List<LeaderboardEntry> Items { get; set; } = new List<LeaderboardEntry>();
        [JsonProperty("nextCursor")] public string NextCursor { get; set; }
    }
    public sealed class SessionHistoryPage
    {
        [JsonProperty("items")] public List<SessionHistoryResponse> Items { get; set; } = new List<SessionHistoryResponse>();
        [JsonProperty("nextCursor")] public string NextCursor { get; set; }
    }
}
