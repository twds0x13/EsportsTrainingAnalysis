using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EsportsTraining.Client.Training.MovingTarget
{
    public sealed class MovingTargetParameters
    {
        [JsonProperty("parameterSchema")] public int ParameterSchema { get; set; } = 1;
        [JsonProperty("areaWidthMeters")] public float AreaWidthMeters { get; set; } = 4f;
        [JsonProperty("areaHeightMeters")] public float AreaHeightMeters { get; set; } = 3f;
        [JsonProperty("centerXMeters")] public float CenterXMeters { get; set; }
        [JsonProperty("centerYMeters")] public float CenterYMeters { get; set; }
        [JsonProperty("distanceMeters")] public float DistanceMeters { get; set; } = 10f;
        [JsonProperty("fieldOfViewDegrees")] public float FieldOfViewDegrees { get; set; } = 70f;
        [JsonProperty("preparationSeconds")] public int PreparationSeconds { get; set; } = 3;
        [JsonProperty("targetRadiusMeters")] public float TargetRadiusMeters { get; set; } = .2f;
        // Trial values only: tune through playtesting before publishing standard presets.
        [JsonProperty("speedMetersPerSecond")] public float SpeedMetersPerSecond { get; set; } = 1.5f;
        [JsonProperty("sampleIntervalMilliseconds")] public int SampleIntervalMilliseconds { get; set; } = 50;
        [JsonProperty("trajectoryType")] public string TrajectoryType { get; set; } = "RandomPolyline";
        public static MovingTargetParameters Parse(JObject snapshot)
        {
            if (snapshot == null || snapshot["parameterSchema"] == null) throw new ArgumentException("Unsupported training parameter snapshot.");
            var result = snapshot.ToObject<MovingTargetParameters>(); result.Validate(); return result;
        }
        public void Validate()
        {
            if (ParameterSchema != 1 || !Finite(AreaWidthMeters) || AreaWidthMeters < .5f || AreaWidthMeters > 10 ||
                !Finite(AreaHeightMeters) || AreaHeightMeters < .5f || AreaHeightMeters > 8 ||
                !Finite(CenterXMeters) || CenterXMeters < -5 || CenterXMeters > 5 || !Finite(CenterYMeters) || CenterYMeters < -4 || CenterYMeters > 4 ||
                !Finite(DistanceMeters) || DistanceMeters < 3 || DistanceMeters > 30 || !Finite(FieldOfViewDegrees) || FieldOfViewDegrees < 45 || FieldOfViewDegrees > 110 ||
                PreparationSeconds < 1 || PreparationSeconds > 10 ||
                !Finite(TargetRadiusMeters) || TargetRadiusMeters < .1f || TargetRadiusMeters > 1f || TargetRadiusMeters * 2 > Math.Min(AreaWidthMeters, AreaHeightMeters) ||
                !Finite(SpeedMetersPerSecond) || SpeedMetersPerSecond < .1f || SpeedMetersPerSecond > 5 ||
                SampleIntervalMilliseconds < 1 || SampleIntervalMilliseconds > 1000 ||
                (TrajectoryType != "RandomPolyline" && TrajectoryType != "FixedPolyline" && TrajectoryType != "RandomBezier"))
                throw new ArgumentException("Invalid moving-target parameters.");
        }
        private static bool Finite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    }
}
