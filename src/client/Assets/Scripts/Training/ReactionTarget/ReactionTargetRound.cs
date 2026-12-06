using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EsportsTraining.Client.Training
{
    /// <summary>Trial settings for the reaction-target rule; ranges are provisional, not product standards.</summary>
    public sealed class ReactionTargetParameters
    {
        public const int MinimumHiddenWaitMilliseconds = 0;
        public const int MaximumHiddenWaitMilliseconds = 5000;

        [JsonProperty("parameterSchema")] public int ParameterSchema { get; set; } = 1;
        [JsonProperty("hiddenWaitMilliseconds")] public int HiddenWaitMilliseconds { get; set; } = 0;
        [JsonProperty("areaWidthMeters")] public float AreaWidthMeters { get; set; } = 4f;
        [JsonProperty("areaHeightMeters")] public float AreaHeightMeters { get; set; } = 3f;
        [JsonProperty("centerXMeters")] public float CenterXMeters { get; set; }
        [JsonProperty("centerYMeters")] public float CenterYMeters { get; set; }
        [JsonProperty("targetRadiusMeters")] public float TargetRadiusMeters { get; set; } = .25f;
        [JsonProperty("distanceMeters")] public float DistanceMeters { get; set; } = 10f;
        [JsonProperty("fieldOfViewDegrees")] public float FieldOfViewDegrees { get; set; } = 70f;
        [JsonProperty("preparationSeconds")] public int PreparationSeconds { get; set; } = 3;

        public void Validate()
        {
            if (ParameterSchema != 1 || HiddenWaitMilliseconds < MinimumHiddenWaitMilliseconds ||
                HiddenWaitMilliseconds > MaximumHiddenWaitMilliseconds || !Finite(AreaWidthMeters) || AreaWidthMeters < .5f || AreaWidthMeters > 10 ||
                !Finite(AreaHeightMeters) || AreaHeightMeters < .5f || AreaHeightMeters > 8 || !Finite(CenterXMeters) || CenterXMeters < -5 || CenterXMeters > 5 ||
                !Finite(CenterYMeters) || CenterYMeters < -4 || CenterYMeters > 4 || !Finite(TargetRadiusMeters) || TargetRadiusMeters < .1f || TargetRadiusMeters > 1f ||
                TargetRadiusMeters * 2 > Math.Min(AreaWidthMeters, AreaHeightMeters) || !Finite(DistanceMeters) || DistanceMeters < 3 || DistanceMeters > 30 ||
                !Finite(FieldOfViewDegrees) || FieldOfViewDegrees < 45 || FieldOfViewDegrees > 110 || PreparationSeconds < 1 || PreparationSeconds > 10)
                throw new ArgumentException("Unsupported reaction-target parameter schema or hidden wait.");
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        public static ReactionTargetParameters Parse(JObject snapshot)
        {
            if (snapshot == null || snapshot["parameterSchema"] == null)
                throw new ArgumentException("Unsupported training parameter snapshot.");
            var result = snapshot.ToObject<ReactionTargetParameters>();
            result.Validate();
            return result;
        }
    }

    public enum ReactionTargetPhase
    {
        NotStarted,
        HiddenWait,
        TargetVisible,
        Finished
    }

    /// <summary>Deterministic reaction-target state machine. Times are monotonic elapsed milliseconds.</summary>
    public sealed class ReactionTargetRound
    {
        private readonly string _endType;
        private readonly int _endValue;
        private readonly int _hiddenWaitMilliseconds;
        private readonly List<long> _reactionTimes = new List<long>();
        private long _segmentStarted;
        private long _activeBefore;
        private long _phaseStarted;
        private bool _paused;

        public ReactionTargetRound(string endType, int endValue, ReactionTargetParameters parameters)
        {
            if (parameters == null) throw new ArgumentNullException(nameof(parameters));
            parameters.Validate();
            if ((endType != "Countdown" && endType != "TargetCount") ||
                (endType == "Countdown" && (endValue < 30 || endValue > 300)) ||
                (endType == "TargetCount" && (endValue < 20 || endValue > 1000)))
                throw new ArgumentException("Invalid end condition.");
            _endType = endType;
            _endValue = endValue;
            _hiddenWaitMilliseconds = parameters.HiddenWaitMilliseconds;
            Phase = ReactionTargetPhase.NotStarted;
        }

        public ReactionTargetPhase Phase { get; private set; }
        public bool Started { get { return Phase != ReactionTargetPhase.NotStarted; } }
        public bool Finished { get { return Phase == ReactionTargetPhase.Finished; } }
        public bool Paused { get { return _paused; } }
        public bool PauseOccurred { get; private set; }
        public string EndConditionType { get { return _endType; } }
        public int EndConditionValue { get { return _endValue; } }
        public long Hits { get; private set; }
        public long Misses { get; private set; }
        public long ActiveDurationMs { get; private set; }
        public long? TargetAppearedAtMs { get; private set; }
        public IList<long> ReactionTimesMs { get { return _reactionTimes.AsReadOnly(); } }
        public decimal? AverageReactionTimeMs { get { return _reactionTimes.Count == 0 ? (decimal?)null : SumReactionTimes() / (decimal)_reactionTimes.Count; } }
        public long? FastestReactionTimeMs { get { return _reactionTimes.Count == 0 ? (long?)null : MinReactionTime(); } }

        public void Start(long now)
        {
            if (Started) throw new InvalidOperationException("Round already started.");
            _segmentStarted = now;
            _phaseStarted = 0;
            Phase = ReactionTargetPhase.HiddenWait;
            if (_hiddenWaitMilliseconds == 0) ShowTarget(0);
        }

        public void Advance(long now)
        {
            if (!Started || Finished || _paused) return;
            ActiveDurationMs = _activeBefore + Math.Max(0, now - _segmentStarted);
            if (_endType == "Countdown" && ActiveDurationMs >= _endValue * 1000L)
            {
                ActiveDurationMs = _endValue * 1000L;
                Phase = ReactionTargetPhase.Finished;
                TargetAppearedAtMs = null;
                return;
            }
            if (Phase == ReactionTargetPhase.HiddenWait && ActiveDurationMs - _phaseStarted >= _hiddenWaitMilliseconds)
                ShowTarget(_phaseStarted + _hiddenWaitMilliseconds);
        }

        /// <summary>Registers a click; returns true only when it hits the visible target.</summary>
        public bool Click(long now) { return Click(now, true); }
        public bool Click(long now, bool hit)
        {
            Advance(now);
            if (!Started || Finished || _paused) return false;
            if (Phase != ReactionTargetPhase.TargetVisible || !TargetAppearedAtMs.HasValue || !hit)
            {
                Misses++;
                return false;
            }

            var reactionTime = ActiveDurationMs - TargetAppearedAtMs.Value;
            if (reactionTime < 0) return false;
            _reactionTimes.Add(reactionTime);
            Hits++;
            TargetAppearedAtMs = null;
            if (_endType == "TargetCount" && Hits >= _endValue)
            {
                Phase = ReactionTargetPhase.Finished;
                return true;
            }
            _phaseStarted = ActiveDurationMs;
            Phase = ReactionTargetPhase.HiddenWait;
            if (_hiddenWaitMilliseconds == 0) ShowTarget(ActiveDurationMs);
            return true;
        }

        public void Pause(long now)
        {
            Advance(now);
            if (!Started || Finished || _paused) return;
            _activeBefore = ActiveDurationMs;
            _paused = true;
            PauseOccurred = true;
        }

        public void Resume(long now)
        {
            if (!_paused || Finished) return;
            _paused = false;
            _segmentStarted = now;
        }

        public void FinishEarly(long now)
        {
            if (!Started || Finished) return;
            Advance(now);
            Phase = ReactionTargetPhase.Finished;
            TargetAppearedAtMs = null;
            PauseOccurred = true;
        }

        private void ShowTarget(long appearedAt)
        {
            Phase = ReactionTargetPhase.TargetVisible;
            TargetAppearedAtMs = appearedAt;
        }

        private decimal SumReactionTimes()
        {
            decimal total = 0;
            for (var i = 0; i < _reactionTimes.Count; i++) total += _reactionTimes[i];
            return total;
        }

        private long MinReactionTime()
        {
            var min = _reactionTimes[0];
            for (var i = 1; i < _reactionTimes.Count; i++) if (_reactionTimes[i] < min) min = _reactionTimes[i];
            return min;
        }
    }
}
