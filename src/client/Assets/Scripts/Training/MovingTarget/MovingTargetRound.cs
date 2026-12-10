using System;
using System.Linq;
using Random = System.Random;
using System.Collections.Generic;
using UnityEngine;

namespace EsportsTraining.Client.Training.MovingTarget
{
    // Deterministic elapsed-time model. Coordinates are meters relative to the area's lower-left corner.
    public sealed class MovingTargetRound
    {
        private readonly MovingTargetParameters _p;
        private readonly Random _random;
        private readonly List<Vector2> _path = new List<Vector2>();
        private long _nextSampleMs;
        public long Hits { get; private set; }
        public long Misses { get; private set; }
        public long TotalSamples { get; private set; }
        public long CoveredSamples { get; private set; }
        public float Coverage { get { return TotalSamples == 0 ? 0f : (float)CoveredSamples / TotalSamples; } }
        public Dictionary<string, decimal> Metrics()
        {
            return TotalSamples == 0 ? new Dictionary<string, decimal>() : new Dictionary<string, decimal> { ["crosshairCoverageRate"] = (decimal)CoveredSamples / TotalSamples };
        }
        public void Start(long now) { if (Started) throw new InvalidOperationException("Round already started."); Started = true; _segmentStarted = now; }
        public void Pause(long now) { Advance(now, _ => TargetPosition); if (!Started || Finished || Paused) return; _activeBefore = _activeMs; Paused = true; PauseOccurred = true; }
        public void Resume(long now) { if (!Paused || Finished) return; Paused = false; _segmentStarted = now; }
        public void FinishEarly(long now) { if (!Started || Finished) return; Pause(now); Finished = true; Paused = false; PauseOccurred = true; }
        public Vector2 TargetPosition { get; private set; }
        public bool Finished { get; private set; }
        private readonly string _endType;
        private readonly int _endValue;
        private long _activeMs, _segmentStarted, _activeBefore;
        public bool Started { get; private set; }
        public bool Paused { get; private set; }
        public bool PauseOccurred { get; private set; }
        public long ActiveDurationMs { get { return _activeMs; } }
        public long ActiveTimeAt(long wallElapsedMilliseconds) { return _activeBefore + Math.Max(0, wallElapsedMilliseconds - _segmentStarted); }
        public string EndConditionType { get { return _endType; } }
        public int EndConditionValue { get { return _endValue; } }

        public MovingTargetRound(MovingTargetParameters parameters, string endType, int endValue, int seed)
        {
            if (parameters == null) throw new ArgumentNullException(nameof(parameters));
            parameters.Validate();
            if ((endType != "Countdown" && endType != "TargetCount") ||
                (endType == "Countdown" && (endValue < 30 || endValue > 300)) ||
                (endType == "TargetCount" && (endValue < 20 || endValue > 1000))) throw new ArgumentException("Invalid end condition.");
            _p = parameters; _endType = endType; _endValue = endValue; _random = new Random(seed);
            GeneratePath(); TargetPosition = _path[0]; _nextSampleMs = parameters.SampleIntervalMilliseconds;
        }
        public Vector2 Advance(long activeElapsedMilliseconds, Func<long, Vector2> aimAtSampleTime)
        {
            if (!Started || Finished || Paused) return TargetPosition;
            if (aimAtSampleTime == null) throw new ArgumentNullException(nameof(aimAtSampleTime));
            _activeMs = Math.Max(_activeMs, _activeBefore + Math.Max(0, activeElapsedMilliseconds - _segmentStarted));
            if (_endType == "Countdown" && _activeMs >= _endValue * 1000L) { _activeMs = _endValue * 1000L; Finished = true; }
            UpdatePosition(_activeMs);
            while (_nextSampleMs <= _activeMs)
            {
                var sampleTarget = PositionAt(_nextSampleMs);
                TotalSamples++;
                if ((aimAtSampleTime(_nextSampleMs) - sampleTarget).sqrMagnitude <= _p.TargetRadiusMeters * _p.TargetRadiusMeters) CoveredSamples++;
                _nextSampleMs += _p.SampleIntervalMilliseconds;
            }
            return TargetPosition;
        }
        public bool Click(Vector2 aimPosition, long activeElapsedMilliseconds)
        {
            Advance(activeElapsedMilliseconds, _ => aimPosition);
            if (Finished) return false;
            if ((aimPosition - TargetPosition).sqrMagnitude > _p.TargetRadiusMeters * _p.TargetRadiusMeters) { Misses++; return false; }
            Hits++; if (_endType == "TargetCount" && Hits >= _endValue) Finished = true;
            return true; // A hit never resets or destroys the moving target.
        }
        private void UpdatePosition(long ms) { TargetPosition = PositionAt(ms); }
        private Vector2 PositionAt(long ms)
        {
            var totalLength = 0f;
            for (var j = 0; j < _path.Count - 1; j++) totalLength += (_path[j + 1] - _path[j]).magnitude;
            var remaining = (ms / 1000.0 * _p.SpeedMetersPerSecond) % totalLength;
            for (var i = 0; i < _path.Count - 1; i++)
            {
                var delta = _path[i + 1] - _path[i]; var length = delta.magnitude;
                if (remaining <= length) return _path[i] + delta * (float)(remaining / length);
                remaining -= length;
            }
            return _path[_path.Count - 1];
        }
        private void GeneratePath()
        {
            var inset = _p.TargetRadiusMeters;
            var w = _p.AreaWidthMeters - 2 * inset; var h = _p.AreaHeightMeters - 2 * inset;
            if (_p.TrajectoryType == "FixedPolyline")
            { _path.Add(new Vector2(inset, inset)); _path.Add(new Vector2(inset + w, inset)); _path.Add(new Vector2(inset + w, inset + h)); _path.Add(new Vector2(inset, inset + h)); _path.Add(new Vector2(inset, inset)); return; }
            if (_p.TrajectoryType == "RandomBezier")
            {
                var a = Point(w,h); var b = Point(w,h); var c = Point(w,h); var d = Point(w,h);
                // Approximate the cubic with a dense polyline; distance is traveled at configured world speed.
                for (var i=0;i<=100;i++) { var t=i/100f; var u=1-t; _path.Add(a*(u*u*u)+b*(3*u*u*t)+c*(3*u*t*t)+d*(t*t*t)+Vector2.one*inset); }
                _path.Add(_path[0]); return;
            }
            for (var i=0;i<12;i++) _path.Add(Point(w,h)+Vector2.one*inset);
            _path.Add(_path[0]);
        }
        private Vector2 Point(float w,float h) { return new Vector2((float)_random.NextDouble()*w,(float)_random.NextDouble()*h); }
    }
}




