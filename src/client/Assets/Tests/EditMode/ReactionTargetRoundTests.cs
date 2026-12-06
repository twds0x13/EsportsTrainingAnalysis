using EsportsTraining.Client.Training;
using NUnit.Framework;
using System;

namespace EsportsTraining.Client.Tests
{
    public sealed class ReactionTargetRoundTests
    {
        [Test]
        public void DefaultsUseZeroHiddenWaitAndShowTargetImmediately()
        {
            var parameters = new ReactionTargetParameters();
            parameters.Validate();
            var round = new ReactionTargetRound("TargetCount", 20, parameters);
            round.Start(100);
            Assert.AreEqual(ReactionTargetPhase.TargetVisible, round.Phase);
            Assert.AreEqual(0L, round.TargetAppearedAtMs);
        }

        [Test]
        public void HiddenWaitTransitionsToVisibleAndHitRecordsReactionTime()
        {
            var round = new ReactionTargetRound("TargetCount", 20,
                new ReactionTargetParameters { HiddenWaitMilliseconds = 500 });
            round.Start(1000);
            Assert.AreEqual(ReactionTargetPhase.HiddenWait, round.Phase);
            Assert.IsFalse(round.Click(1499));
            round.Advance(1500);
            Assert.AreEqual(ReactionTargetPhase.TargetVisible, round.Phase);
            Assert.AreEqual(500L, round.TargetAppearedAtMs);
            Assert.IsTrue(round.Click(1680));
            Assert.AreEqual(180L, round.ReactionTimesMs[0]);
            Assert.AreEqual(180m, round.AverageReactionTimeMs);
            Assert.AreEqual(180L, round.FastestReactionTimeMs);
            Assert.AreEqual(ReactionTargetPhase.HiddenWait, round.Phase);
        }

        [Test]
        public void MissDuringVisiblePhaseKeepsTheTargetVisibleAndDoesNotRecordReactionTime()
        {
            var round = new ReactionTargetRound("TargetCount", 20, new ReactionTargetParameters());
            round.Start(0);
            Assert.IsFalse(round.Click(10, false));
            Assert.AreEqual(1L, round.Misses);
            Assert.AreEqual(ReactionTargetPhase.TargetVisible, round.Phase);
            Assert.AreEqual(0L, round.Hits);
            Assert.IsNull(round.AverageReactionTimeMs);
        }

        [Test]
        public void CountdownFinishesAtBoundaryAndRejectsLaterClicks()
        {
            var round = new ReactionTargetRound("Countdown", 30, new ReactionTargetParameters());
            round.Start(10000);
            round.Advance(40000);
            Assert.IsTrue(round.Finished);
            Assert.AreEqual(30000L, round.ActiveDurationMs);
            Assert.IsFalse(round.Click(40001));
            Assert.AreEqual(0L, round.Hits);
        }

        [Test]
        public void TargetCountFinishesOnlyAfterTheConfiguredValidHits()
        {
            var round = new ReactionTargetRound("TargetCount", 20, new ReactionTargetParameters());
            round.Start(0);
            for (var i = 0; i < 19; i++)
            {
                Assert.IsTrue(round.Click(i));
                Assert.IsFalse(round.Finished);
            }
            Assert.IsTrue(round.Click(19));
            Assert.IsTrue(round.Finished);
            Assert.AreEqual(20L, round.Hits);
            Assert.AreEqual(0.95m, round.AverageReactionTimeMs);
            Assert.AreEqual(0L, round.FastestReactionTimeMs);
        }

        [Test]
        public void ValidationEnforcesTrialWaitRangeAndSupportedSnapshot()
        {
            var parameters = new ReactionTargetParameters { HiddenWaitMilliseconds = -1 };
            Assert.Throws<ArgumentException>(() => parameters.Validate());
            parameters.HiddenWaitMilliseconds = ReactionTargetParameters.MaximumHiddenWaitMilliseconds + 1;
            Assert.Throws<ArgumentException>(() => parameters.Validate());
            Assert.Throws<ArgumentException>(() => new ReactionTargetRound("Countdown", 29, new ReactionTargetParameters()));
        }

        [Test]
        public void PauseStopsTheTrainingClockAndPreservesThePendingWait()
        {
            var round = new ReactionTargetRound("Countdown", 30,
                new ReactionTargetParameters { HiddenWaitMilliseconds = 1000 });
            round.Start(0);
            round.Pause(400);
            round.Resume(10000);
            round.Advance(10599);
            Assert.AreEqual(ReactionTargetPhase.HiddenWait, round.Phase);
            round.Advance(10600);
            Assert.AreEqual(ReactionTargetPhase.TargetVisible, round.Phase);
        }
    }
}
