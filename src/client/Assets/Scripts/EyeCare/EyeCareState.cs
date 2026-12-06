using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EsportsTraining.Client.EyeCare
{
    public sealed class EyeCareLocalState
    {
        [JsonProperty("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonProperty("intervalMinutes")] public int IntervalMinutes { get; set; } = EyeCareRules.DefaultIntervalMinutes;
        [JsonProperty("accumulatedTrainingMilliseconds")] public long AccumulatedTrainingMilliseconds { get; set; }
        [JsonProperty("restUntilUtc")] public DateTimeOffset? RestUntilUtc { get; set; }
        [JsonProperty("trainingEligibleAfterUtc")] public DateTimeOffset? TrainingEligibleAfterUtc { get; set; }
        [JsonProperty("pendingClosedDurationMilliseconds")] public long PendingClosedDurationMilliseconds { get; set; }
        [JsonProperty("lastApplicationClosedAtUtc")] public DateTimeOffset? LastApplicationClosedAtUtc { get; set; }
        [JsonProperty("appliedSessionIds")] public List<Guid> AppliedSessionIds { get; set; } = new List<Guid>();

        public bool IsRestRequired(DateTimeOffset nowUtc) => RestUntilUtc.HasValue && RestUntilUtc.Value > nowUtc;

        public void Validate()
        {
            if (SchemaVersion != 1) throw new InvalidOperationException("Unsupported eye-care state schema.");
            if (IntervalMinutes < EyeCareRules.MinimumIntervalMinutes || IntervalMinutes > EyeCareRules.MaximumIntervalMinutes)
                throw new InvalidOperationException("Eye-care interval is outside the supported range.");
            if (AccumulatedTrainingMilliseconds < 0) throw new InvalidOperationException("Accumulated eye-care time cannot be negative.");
            if (PendingClosedDurationMilliseconds < 0) throw new InvalidOperationException("Pending app close duration cannot be negative.");
            if (AppliedSessionIds == null) AppliedSessionIds = new List<Guid>();
        }
    }

    public static class EyeCareRules
    {
        public const int DefaultIntervalMinutes = 30;
        public const int MinimumIntervalMinutes = 15;
        public const int MaximumIntervalMinutes = 60;
        public const int RequiredRestMinutes = 5;
        public const long MillisecondsPerMinute = 60000;
        public const long LongApplicationCloseMilliseconds = 300000;

        public static bool RecordSession(EyeCareLocalState state, Guid sessionId, long activeMilliseconds, DateTimeOffset endedAtUtc)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (sessionId == Guid.Empty) throw new ArgumentException("Session ID is required.", nameof(sessionId));
            if (activeMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(activeMilliseconds));
            state.Validate();
            if (state.AppliedSessionIds.Contains(sessionId)) return state.IsRestRequired(endedAtUtc);
            state.AppliedSessionIds.Add(sessionId);
            if (state.IsRestRequired(endedAtUtc)) return true;
            if (state.TrainingEligibleAfterUtc.HasValue && endedAtUtc.ToUniversalTime() <= state.TrainingEligibleAfterUtc.Value) return false;

            state.AccumulatedTrainingMilliseconds = checked(state.AccumulatedTrainingMilliseconds + activeMilliseconds);
            if (state.AccumulatedTrainingMilliseconds >= (long)state.IntervalMinutes * MillisecondsPerMinute)
            {
                state.AccumulatedTrainingMilliseconds = 0;
                state.RestUntilUtc = endedAtUtc.AddMinutes(RequiredRestMinutes);
                return true;
            }
            return false;
        }

        public static long ApplyApplicationResume(EyeCareLocalState state, DateTimeOffset nowUtc)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.Validate();
            if (!state.LastApplicationClosedAtUtc.HasValue) return 0;
            var elapsed = nowUtc - state.LastApplicationClosedAtUtc.Value;
            state.LastApplicationClosedAtUtc = null;
            if (elapsed <= TimeSpan.Zero) return 0;
            var milliseconds = elapsed.TotalMilliseconds >= long.MaxValue ? long.MaxValue : (long)elapsed.TotalMilliseconds;
            if (milliseconds > LongApplicationCloseMilliseconds)
            {
                state.PendingClosedDurationMilliseconds = Math.Max(state.PendingClosedDurationMilliseconds, milliseconds);
                if (state.IsRestRequired(nowUtc)) return milliseconds;
                state.TrainingEligibleAfterUtc = nowUtc.ToUniversalTime();
                state.AccumulatedTrainingMilliseconds = 0;
                state.RestUntilUtc = null;
            }
            else if (state.RestUntilUtc.HasValue && state.RestUntilUtc.Value <= nowUtc)
            {
                state.RestUntilUtc = null;
                state.AccumulatedTrainingMilliseconds = 0;
            }
            return milliseconds;
        }

        public static void RecordApplicationClose(EyeCareLocalState state, DateTimeOffset closedAtUtc)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.LastApplicationClosedAtUtc = closedAtUtc;
        }

        public static void MergeServerState(
            EyeCareLocalState local,
            int intervalMinutes,
            long accumulatedTrainingMilliseconds,
            DateTimeOffset? restUntilUtc,
            DateTimeOffset? trainingEligibleAfterUtc,
            DateTimeOffset serverTimeUtc,
            DateTimeOffset localNowUtc,
            bool hasPendingLocalSessions)
        {
            if (local == null) throw new ArgumentNullException(nameof(local));
            if (intervalMinutes < MinimumIntervalMinutes || intervalMinutes > MaximumIntervalMinutes)
                throw new ArgumentOutOfRangeException(nameof(intervalMinutes));
            if (accumulatedTrainingMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(accumulatedTrainingMilliseconds));

            local.IntervalMinutes = intervalMinutes;
            local.TrainingEligibleAfterUtc = trainingEligibleAfterUtc;
            var remaining = restUntilUtc.HasValue ? restUntilUtc.Value - serverTimeUtc : TimeSpan.Zero;
            if (remaining > TimeSpan.Zero)
            {
                local.RestUntilUtc = localNowUtc.Add(remaining);
                local.AccumulatedTrainingMilliseconds = 0;
            }
            else if (local.IsRestRequired(localNowUtc))
            {
                // An offline result may have started a local rest that the server has not received yet.
            }
            else
            {
                local.RestUntilUtc = null;
                if (!hasPendingLocalSessions) local.AccumulatedTrainingMilliseconds = accumulatedTrainingMilliseconds;
            }
            if (!hasPendingLocalSessions) local.AppliedSessionIds.Clear();
        }
    }
}
