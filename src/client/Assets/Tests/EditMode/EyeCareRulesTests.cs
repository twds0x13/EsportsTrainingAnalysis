using System;
using System.IO;
using EsportsTraining.Client.EyeCare;
using NUnit.Framework;

namespace EsportsTraining.Client.Tests
{
    public sealed class EyeCareRulesTests
    {
        private static readonly DateTimeOffset Start = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

        [Test]
        public void DefaultsAndIntervalsUseTheSpecifiedBounds()
        {
            var state = new EyeCareLocalState();
            state.Validate();
            Assert.AreEqual(30, state.IntervalMinutes);
            state.IntervalMinutes = 15; state.Validate();
            state.IntervalMinutes = 60; state.Validate();
            state.IntervalMinutes = 14;
            Assert.Throws<InvalidOperationException>(() => state.Validate());
        }

        [Test]
        public void SessionThresholdStartsFiveMinuteRestAtSessionEndAndDeduplicatesReplays()
        {
            var state = new EyeCareLocalState { IntervalMinutes = 15 };
            var id = Guid.NewGuid();
            Assert.IsTrue(EyeCareRules.RecordSession(state, id, 15 * EyeCareRules.MillisecondsPerMinute, Start));
            Assert.AreEqual(Start.AddMinutes(5), state.RestUntilUtc);
            Assert.AreEqual(0, state.AccumulatedTrainingMilliseconds);
            Assert.IsTrue(EyeCareRules.RecordSession(state, id, 15 * EyeCareRules.MillisecondsPerMinute, Start));
            Assert.AreEqual(Start.AddMinutes(5), state.RestUntilUtc);
        }

        [Test]
        public void ApplicationCloseMustExceedFiveMinutesToResetAndActiveRestContinuesWhileClosed()
        {
            var state = new EyeCareLocalState { AccumulatedTrainingMilliseconds = 1234 };
            EyeCareRules.RecordApplicationClose(state, Start);
            Assert.AreEqual(300000, EyeCareRules.ApplyApplicationResume(state, Start.AddMinutes(5)));
            Assert.AreEqual(1234, state.AccumulatedTrainingMilliseconds);

            EyeCareRules.RecordApplicationClose(state, Start);
            EyeCareRules.ApplyApplicationResume(state, Start.AddMinutes(5).AddMilliseconds(1));
            Assert.AreEqual(0, state.AccumulatedTrainingMilliseconds);
            Assert.AreEqual(300001, state.PendingClosedDurationMilliseconds);

            state.RestUntilUtc = Start.AddMinutes(4);
            state.RestPendingConfirmation = true;
            EyeCareRules.RecordApplicationClose(state, Start);
            EyeCareRules.ApplyApplicationResume(state, Start.AddMinutes(6));
            Assert.IsTrue(state.IsRestRequired(Start.AddMinutes(6)));
            Assert.AreEqual(Start.AddMinutes(4), state.RestUntilUtc, "Elapsed rest still requires explicit confirmation after relaunch.");
        }

        [Test]
        public void ServerMergePreservesOfflineRestAndUsesServerRemainingTime()
        {
            var state = new EyeCareLocalState { IntervalMinutes = 30, AccumulatedTrainingMilliseconds = 1200 };
            var localNow = Start.AddHours(1);
            EyeCareRules.MergeServerState(state, 30, 0, Start.AddMinutes(3), true,
                Start.AddMinutes(3), Start, localNow, hasPendingLocalSessions: true);
            Assert.AreEqual(localNow.AddMinutes(3), state.RestUntilUtc);
            Assert.AreEqual(0, state.AccumulatedTrainingMilliseconds);
        }

        [Test]
        public void ExpiredServerRestRemainsRequiredUntilAcknowledged()
        {
            var state = new EyeCareLocalState { AccumulatedTrainingMilliseconds = 1200 };
            var now = Start.AddMinutes(10);
            EyeCareRules.MergeServerState(state, 30, 0, Start.AddMinutes(4), true,
                Start.AddMinutes(4), Start.AddMinutes(5), now, hasPendingLocalSessions: false);

            Assert.IsTrue(state.IsRestRequired(now));
            Assert.IsTrue(state.RestPendingConfirmation);
            Assert.Less(state.RestUntilUtc.Value, now);

            state.RestPendingConfirmation = false;
            state.RestUntilUtc = null;
            Assert.IsFalse(state.IsRestRequired(now));
        }

        [Test]
        public void PendingSessionsBeforeAResetAreNotRecountedAfterServerReconciliation()
        {
            var state = new EyeCareLocalState { IntervalMinutes = 30, TrainingEligibleAfterUtc = Start.AddMinutes(5) };
            Assert.IsFalse(EyeCareRules.RecordSession(state, Guid.NewGuid(), EyeCareRules.MillisecondsPerMinute,
                Start.AddMinutes(4)));
            Assert.AreEqual(0, state.AccumulatedTrainingMilliseconds);
        }

        [Test]
        public void StateStoreIsAccountAndServerScopedAndRecoversBackup()
        {
            var directory = Path.Combine(Path.GetTempPath(), "eye-care-tests", Guid.NewGuid().ToString("N"));
            try
            {
                var store = new EyeCareStateStore(directory);
                const string account = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
                var state = new EyeCareLocalState { IntervalMinutes = 45, AccumulatedTrainingMilliseconds = 123 };
                store.Save(account, "https://api.example", state);
                Assert.AreEqual(45, store.Load(account, "https://api.example").IntervalMinutes);
                Assert.AreNotEqual(store.GetPath(account, "https://api.example"), store.GetPath(account, "https://other.example"));
                Assert.AreNotEqual(store.GetPath(account, "https://api.example"), store.GetPath(new string('b', 64), "https://api.example"));
                var next = new EyeCareLocalState { IntervalMinutes = 50, AccumulatedTrainingMilliseconds = 456 };
                store.Save(account, "https://api.example", next);
                File.WriteAllText(store.GetPath(account, "https://api.example"), "{ broken json");
                Assert.AreEqual(45, store.Load(account, "https://api.example").IntervalMinutes);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
