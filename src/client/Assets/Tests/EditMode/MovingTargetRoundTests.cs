using System;
using EsportsTraining.Client.Training.MovingTarget;
using NUnit.Framework;
using UnityEngine;

namespace EsportsTraining.Client.Tests
{
    public sealed class MovingTargetRoundTests
    {
        [Test] public void FixedPolylineMovesAtConfiguredSpeedAndHitDoesNotDestroyTarget()
        {
            var p = new MovingTargetParameters { TrajectoryType = "FixedPolyline", SpeedMetersPerSecond = 1f };
            var r = new MovingTargetRound(p, "Countdown", 30, 1); r.Start(0); var before = r.TargetPosition;
            Assert.IsTrue(r.Click(before, 0)); Assert.AreEqual(1, r.Hits); Assert.AreEqual(before, r.TargetPosition);
            r.Advance(1000, _ => Vector2.zero); Assert.That(r.TargetPosition.x, Is.EqualTo(before.x + 1).Within(.001));
        }
        [Test] public void FixedTimeSamplesCountAllIntervalsAndUseSampleTimeAim()
        {
            var p = new MovingTargetParameters { TrajectoryType = "FixedPolyline", SampleIntervalMilliseconds = 100 };
            var r = new MovingTargetRound(p, "Countdown", 30, 2); r.Start(0);
            var initial = r.TargetPosition;
            r.Advance(350, t => t == 100 ? initial + Vector2.right * .1f : Vector2.zero);
            Assert.AreEqual(3, r.TotalSamples); Assert.AreEqual(1, r.CoveredSamples); Assert.That(r.Coverage, Is.EqualTo(1f/3).Within(.001));
        }
        [Test] public void TargetCountEndsOnlyAfterHitsAndCountdownCapsSampling()
        {
            var p = new MovingTargetParameters { TrajectoryType = "FixedPolyline" };
            var count = new MovingTargetRound(p, "TargetCount", 20, 1); count.Start(0); count.Click(Vector2.zero, 0); Assert.AreEqual(1, count.Misses); Assert.IsFalse(count.Finished);
            var timed = new MovingTargetRound(p, "Countdown", 30, 1); timed.Start(0); timed.Advance(40000, _ => Vector2.zero); Assert.IsTrue(timed.Finished); Assert.AreEqual(600, timed.TotalSamples);
        }
        [Test] public void AllTrajectoryKindsStayWithinTargetInsetBounds()
        {
            foreach (var kind in new[] { "RandomPolyline", "FixedPolyline", "RandomBezier" })
            { var r = new MovingTargetRound(new MovingTargetParameters { TrajectoryType = kind }, "Countdown", 30, 123); r.Start(0); for (var t=0;t<=100000;t+=1000) { var q=r.Advance(t, _ => Vector2.zero); Assert.That(q.x, Is.InRange(.2f,3.8f)); Assert.That(q.y, Is.InRange(.2f,2.8f)); } }
        }
        [Test] public void PauseStopsTheMovementAndSamplingClockAndOmitsMissingCoverageMetric()
        {
            var p = new MovingTargetParameters { TrajectoryType = "FixedPolyline", SampleIntervalMilliseconds = 100 };
            var round = new MovingTargetRound(p, "Countdown", 30, 5);
            Assert.IsFalse(round.Metrics().ContainsKey("crosshairCoverageRate"));
            round.Start(0); var initial = round.TargetPosition;
            round.Advance(50, _ => initial); round.Pause(50);
            var pausedPosition = round.TargetPosition;
            round.Advance(1000, _ => Vector2.zero);
            Assert.AreEqual(0, round.TotalSamples); Assert.AreEqual(pausedPosition, round.TargetPosition);
            round.Resume(1000); round.Advance(1049, _ => initial);
            Assert.AreEqual(0, round.TotalSamples);
            round.Advance(1050, _ => initial);
            Assert.AreEqual(1, round.TotalSamples);
            Assert.AreEqual(1m, round.Metrics()["crosshairCoverageRate"]);
        }
        [Test] public void TrialConfigurationRejectsInvalidValues()
        { var p=new MovingTargetParameters(); p.Validate(); p.SpeedMetersPerSecond=float.NaN; Assert.Throws<ArgumentException>(()=>p.Validate()); }
    }
}
