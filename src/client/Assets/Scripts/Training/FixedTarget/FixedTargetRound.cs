using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EsportsTraining.Client.Training
{
    public sealed class FixedTargetParameters
    {
        [JsonProperty("parameterSchema")] public int ParameterSchema { get; set; } = 1;
        [JsonProperty("distanceMeters")] public float DistanceMeters { get; set; } = 10;
        [JsonProperty("targetDiameterMeters")] public float TargetDiameterMeters { get; set; } = 1;
        [JsonProperty("areaWidthMeters")] public float AreaWidthMeters { get; set; } = 4;
        [JsonProperty("areaHeightMeters")] public float AreaHeightMeters { get; set; } = 3;
        [JsonProperty("centerXMeters")] public float CenterXMeters { get; set; }
        [JsonProperty("centerYMeters")] public float CenterYMeters { get; set; }
        [JsonProperty("fieldOfViewDegrees")] public float FieldOfViewDegrees { get; set; } = 70;
        [JsonProperty("preparationSeconds")] public int PreparationSeconds { get; set; } = 3;
        public void Validate()
        {
            Check(DistanceMeters, 3, 30, "Distance (m)");
            Check(TargetDiameterMeters, .2f, 2, "Diameter (m)");
            Check(AreaWidthMeters, 1, 10, "Area width (m)");
            Check(AreaHeightMeters, 1, 8, "Area height (m)");
            Check(CenterXMeters, -5, 5, "Area horizontal offset (m)");
            Check(CenterYMeters, -4, 4, "Area vertical offset (m)");
            Check(FieldOfViewDegrees, 45, 110, "Field of view");
            if (ParameterSchema != 1 || PreparationSeconds < 1 || PreparationSeconds > 10 ||
                TargetDiameterMeters > Math.Min(AreaWidthMeters, AreaHeightMeters) / 2)
                throw new ArgumentException("Unsupported parameter schema, preparation time, or overlapping grid targets.");
        }
        private static void Check(float value, float min, float max, string label)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
                throw new ArgumentException(label + " must be between " + min + " and " + max + ".");
        }
        public static FixedTargetParameters Parse(JObject snapshot)
        {
            if (snapshot == null || snapshot["parameterSchema"] == null) throw new ArgumentException("Unsupported training parameter snapshot.");
            var result = snapshot.ToObject<FixedTargetParameters>(); result.Validate(); return result;
        }
    }

    // All times are elapsed monotonic milliseconds supplied by the caller; Unity frame rate is not the clock.
    public sealed class FixedTargetRound
    {
        private readonly Random _random;
        private readonly string _endType;
        private readonly int _endValue;
        private long _segmentStarted, _activeBefore, _lastHit = -1, _intervalSum;
        public FixedTargetRound(string endType, int endValue, int seed)
        {
            if ((endType != "Countdown" && endType != "TargetCount") ||
                (endType == "Countdown" && (endValue < 30 || endValue > 300)) ||
                (endType == "TargetCount" && (endValue < 20 || endValue > 1000)))
                throw new ArgumentException("Invalid end condition.");
            _endType = endType; _endValue = endValue; _random = new Random(seed);
        }
        public bool Started { get; private set; }
        public bool Paused { get; private set; }
        public bool Finished { get; private set; }
        public bool PauseOccurred { get; private set; }
        public long Hits { get; private set; }
        public long Misses { get; private set; }
        public int TargetIndex { get; private set; } = -1;
        public long ActiveDurationMs { get; private set; }
        public decimal? AverageIntervalMs { get { return Hits < 2 ? (decimal?)null : _intervalSum / (decimal)(Hits - 1); } }
        public void Start(long now)
        {
            if (Started) throw new InvalidOperationException("Round already started.");
            Started = true; _segmentStarted = now; TargetIndex = _random.Next(9);
        }
        public void Advance(long now)
        {
            if (!Started || Finished || Paused) return;
            ActiveDurationMs = _activeBefore + Math.Max(0, now - _segmentStarted);
            if (_endType == "Countdown" && ActiveDurationMs >= _endValue * 1000L)
            { ActiveDurationMs = _endValue * 1000L; Finished = true; }
        }
        public void Click(bool hit, long now)
        {
            Advance(now); if (!Started || Paused || Finished) return;
            if (!hit) { Misses++; return; }
            Hits++;
            if (_lastHit >= 0) _intervalSum += ActiveDurationMs - _lastHit;
            _lastHit = ActiveDurationMs;
            // Pick one of the other eight locations with no rejection loop or bias.
            var next = _random.Next(8); TargetIndex = next >= TargetIndex ? next + 1 : next;
            if (_endType == "TargetCount" && Hits >= _endValue) Finished = true;
        }
        public void Pause(long now)
        {
            Advance(now); if (!Started || Finished || Paused) return;
            _activeBefore = ActiveDurationMs; Paused = true; PauseOccurred = true;
        }
        public void Resume(long now)
        { if (!Paused || Finished) return; Paused = false; _segmentStarted = now; }
        public void FinishEarly(long now)
        { if (!Started || Finished) return; Pause(now); Finished = true; Paused = false; PauseOccurred = true; }
        public Dictionary<string, decimal> Metrics()
        {
            var result = new Dictionary<string, decimal>();
            if (AverageIntervalMs.HasValue) result["averageClickIntervalMs"] = AverageIntervalMs.Value;
            return result;
        }
    }
}
