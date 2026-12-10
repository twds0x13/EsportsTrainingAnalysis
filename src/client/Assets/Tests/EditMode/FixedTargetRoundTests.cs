using System;
using System.IO;
using EsportsTraining.Client.Training;
using EsportsTraining.Client.Persistence;
using NUnit.Framework;

namespace EsportsTraining.Client.Tests
{
    public sealed class FixedTargetRoundTests
    {
        [Test]
        public void GridNeverRepeatsAndCountModeFinishesOnHitsOnly()
        {
            var round = new FixedTargetRound("TargetCount", 20, 123); round.Start(0); int previous = round.TargetIndex;
            for (int i = 1; i <= 20; i++)
            { round.Click(false, i * 100 - 10); Assert.IsFalse(round.Finished); round.Click(true, i * 100); Assert.AreNotEqual(previous, round.TargetIndex); Assert.That(round.TargetIndex, Is.InRange(0, 8)); previous = round.TargetIndex; }
            Assert.IsTrue(round.Finished); Assert.AreEqual(20, round.Hits); Assert.AreEqual(20, round.Misses); Assert.AreEqual(100, round.AverageIntervalMs);
        }
        [Test]
        public void CountdownExcludesPreparationAndPauseAndClampsTheFinalFrame()
        {
            var round = new FixedTargetRound("Countdown", 30, 3); round.Start(10000); round.Click(true, 11000); round.Pause(12000);
            round.Click(true, 25000); round.Advance(25000); Assert.AreEqual(2000, round.ActiveDurationMs); Assert.AreEqual(1, round.Hits);
            round.Resume(30000); round.Click(true, 31000); Assert.AreEqual(2000, round.AverageIntervalMs);
            round.Advance(65000); Assert.AreEqual(30000, round.ActiveDurationMs); Assert.IsTrue(round.Finished); Assert.IsTrue(round.PauseOccurred);
        }
        [Test]
        public void NoInputBeforeStartAndNoInputAfterFinish()
        { var r = new FixedTargetRound("Countdown", 30, 1); r.Click(true, 0); Assert.AreEqual(0, r.Hits); r.Start(0); r.Advance(30000); r.Click(true, 30000); Assert.AreEqual(0, r.Hits); Assert.IsEmpty(r.Metrics()); }
        [Test]
        public void EarlyExitInvalidatesTheRunAndKeepsActualDuration()
        { var r = new FixedTargetRound("TargetCount", 20, 1); r.Start(0); r.Click(true, 100); r.FinishEarly(500); Assert.IsTrue(r.Finished); Assert.IsTrue(r.PauseOccurred); Assert.AreEqual(500, r.ActiveDurationMs); Assert.IsEmpty(r.Metrics()); }
        [Test]
        public void DefaultsArePlayableAndRejectNonFiniteOrOverlappingParameters()
        { var p = new FixedTargetParameters(); p.Validate(); p.TargetDiameterMeters = float.NaN; Assert.Throws<ArgumentException>(() => p.Validate()); p.TargetDiameterMeters = 2; Assert.Throws<ArgumentException>(() => p.Validate()); }
        [Test]
        public void SnapshotRequiresSupportedSchema()
        { var p = new FixedTargetParameters { ParameterSchema = 2 }; Assert.Throws<ArgumentException>(() => p.Validate()); }
        [Test]
        public void ExitKeyAndSensitivityValidationPreservesAnEscapeChannel()
        { var s = new ClientSettings { ExitKey = "F8", MouseSensitivity = .2f }; s.Validate(); s.ExitKey = "None"; Assert.Throws<InvalidDataException>(() => s.Validate()); s.ExitKey = "Escape"; s.MouseSensitivity = float.PositiveInfinity; Assert.Throws<InvalidDataException>(() => s.Validate()); }
        [Test]
        public void StoreEnumeratesAndRecoversBackupWithoutCrossAccountLeak()
        {
            var path = Path.Combine(Path.GetTempPath(), "AimLoopTests", Guid.NewGuid().ToString("N"));
            try
            {
                var key = new string('a', 64); var other = new string('b', 64); var store = new LocalSessionFileStore(path); var id = Guid.NewGuid();
                var record = new LocalSessionRecord { SessionId = id, AccountKey = key, SyncStatus = "Pending" }; store.Save(record); record.SyncStatus = "Uploaded"; store.Save(record);
                File.WriteAllText(store.GetPath(key, id), "broken"); string warning; var list = store.LoadAll(key, out warning); Assert.AreEqual(1, list.Count); Assert.AreEqual("Pending", list[0].SyncStatus); Assert.IsEmpty(store.LoadAll(other, out warning));
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }
    }
}
