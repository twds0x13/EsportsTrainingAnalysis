using System;
using System.IO;
using System.Reflection;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Core;
using EsportsTraining.Client.Persistence;
using EsportsTraining.Client.Session;
using NUnit.Framework;

namespace EsportsTraining.Client.Tests
{
    public sealed class ClientFoundationTests
    {
        private string _temporaryDirectory;

        [SetUp]
        public void SetUp()
        {
            _temporaryDirectory = Path.Combine(Path.GetTempPath(), "EsportsTrainingTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temporaryDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_temporaryDirectory)) Directory.Delete(_temporaryDirectory, true);
        }

        [Test]
        public void OidcAuthorization_RequestsFreshAuthenticationAfterSignOut()
        {
            var build = typeof(OidcPkceLogin).GetMethod("BuildAuthorizationUrl", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(build);
            var loginUrl = (string)build.Invoke(null, new object[] { "https://identity.example/auth", "client", "http://127.0.0.1/callback/", "state", "challenge", false, true });
            StringAssert.EndsWith("&prompt=login", loginUrl);
            var initialLoginUrl = (string)build.Invoke(null, new object[] { "https://identity.example/auth", "client", "http://127.0.0.1/callback/", "state", "challenge", false, false });
            StringAssert.DoesNotContain("prompt=", initialLoginUrl);
            var registrationUrl = (string)build.Invoke(null, new object[] { "https://identity.example/auth", "client", "http://127.0.0.1/callback/", "state", "challenge", true, true });
            StringAssert.EndsWith("&prompt=create", registrationUrl);
        }

        [Test]
        public void PageFlow_UsesSettingsAsANormalPageAndBlocksNavigationBehindOverlay()
        {
            var flow = new PageFlow();
            Assert.IsFalse(flow.TryNavigate(AppPage.Training));
            Assert.IsTrue(flow.TryNavigate(AppPage.Settings));
            Assert.IsTrue(flow.TryOpenOverlay(OverlayKind.Message));
            Assert.IsFalse(flow.TryNavigate(AppPage.Home));
            Assert.IsFalse(flow.TryOpenOverlay(OverlayKind.Message));
            OverlayKind closed;
            Assert.IsTrue(flow.TryCloseTopOverlay(out closed));
            Assert.AreEqual(OverlayKind.Message, closed);
            Assert.IsTrue(flow.TryNavigate(AppPage.Home));
            Assert.IsTrue(flow.TryNavigate(AppPage.TrainingSetup));
            Assert.IsTrue(flow.TryNavigate(AppPage.Home));
        }

        [Test]
        public void SettingsStore_RestoresSavedValuesAndFallsBackToBackup()
        {
            var path = Path.Combine(_temporaryDirectory, "settings.json");
            var store = new ClientSettingsStore(path);
            store.Save(new ClientSettings { ApiBaseUrl = "https://localhost:5080" });
            store.Save(new ClientSettings { ApiBaseUrl = "https://training.dev.internal:5080" });
            Assert.AreEqual("https://training.dev.internal:5080", store.Load().ApiBaseUrl);

            File.WriteAllText(path, "{\"apiBaseUrl\":\"http://localhost:5080\"}");
            Assert.AreEqual("https://localhost:5080", store.Load().ApiBaseUrl);
            Assert.AreEqual("https://localhost:5080", store.Load().ApiBaseUrl);
        }

        [Test]
        public void SettingsStore_PersistsDisplaySettingsAndDefaultsToBorderlessUnlimited()
        {
            var path = Path.Combine(_temporaryDirectory, "display-settings.json");
            var store = new ClientSettingsStore(path);
            var defaults = store.Load();
            Assert.AreEqual("Borderless", defaults.FullscreenMode);
            Assert.AreEqual(-1, defaults.FrameRate);
            store.Save(new ClientSettings
            {
                FullscreenMode = "Windowed", ResolutionWidth = 1920, ResolutionHeight = 1080, FrameRate = 144
            });
            var saved = store.Load();
            Assert.AreEqual("Windowed", saved.FullscreenMode);
            Assert.AreEqual(1920, saved.ResolutionWidth);
            Assert.AreEqual(1080, saved.ResolutionHeight);
            Assert.AreEqual(144, saved.FrameRate);
        }

        [Test]
        public void SettingsStore_RejectsNonHttpsUrls()
        {
            var store = new ClientSettingsStore(Path.Combine(_temporaryDirectory, "settings.json"));
            Assert.Throws<InvalidDataException>(() => store.Save(new ClientSettings { ApiBaseUrl = "http://localhost:5080" }));
            Assert.Throws<InvalidDataException>(() => store.Save(new ClientSettings { ApiBaseUrl = "https://user:secret@localhost:5080" }));
        }

        [Test]
        public void LocalSessionStore_RestoresBackupAfterPrimaryFileCorruption()
        {
            var accountKey = LocalAccountKey.FromExternalIdentity("https://identity.example", "player-1");
            var sessionId = Guid.NewGuid();
            var store = new LocalSessionFileStore(_temporaryDirectory);
            store.Save(new LocalSessionRecord { AccountKey = accountKey, SessionId = sessionId, ExerciseType = "FixedTarget" });
            store.Save(new LocalSessionRecord { AccountKey = accountKey, SessionId = sessionId, ExerciseType = "MovingTarget" });

            var primaryPath = store.GetPath(accountKey, sessionId);
            File.WriteAllText(primaryPath, "{\"sessionId\":\"" + Guid.NewGuid().ToString("D") + "\",\"accountKey\":\"" + accountKey + "\",\"exerciseType\":\"ReactionTarget\"}");
            var recovered = store.Load(accountKey, sessionId);

            Assert.AreEqual("FixedTarget", recovered.ExerciseType);
            Assert.AreEqual("FixedTarget", store.Load(accountKey, sessionId).ExerciseType);
        }

        [Test]
        public void LocalSessionStore_RejectsAccountKeysThatCanEscapeTheAccountDirectory()
        {
            var store = new LocalSessionFileStore(_temporaryDirectory);
            Assert.Throws<ArgumentException>(() => store.GetPath("../other", Guid.NewGuid()));
        }

        [Test]
        public void MonotonicElapsedTime_UsesTimestampFrequencyAndClampsBackwardsValues()
        {
            var source = new FixedTimeSource(1000000);
            Assert.AreEqual(2501, SystemClientTimeSource.ElapsedMilliseconds(source, 100, 2501250));
            Assert.AreEqual(0, SystemClientTimeSource.ElapsedMilliseconds(source, 200, 100));
        }

        [Test]
        public void ConnectivityLog_UsesMonotonicElapsedTimeAndUtcObservationTime()
        {
            var source = new FixedTimeSource(1000)
            {
                Timestamp = 1500,
                CurrentUtc = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.FromHours(8))
            };
            var tracker = new ConnectivityLogTracker();
            tracker.Observe(ConnectivityState.Connected, 1000, source);
            source.Timestamp = 2000;
            tracker.Observe(ConnectivityState.Connected, 1000, source);
            source.Timestamp = 3000;
            tracker.Observe(ConnectivityState.Disconnected, 1000, source);

            Assert.AreEqual(2, tracker.Events.Count);
            Assert.AreEqual(500, tracker.Events[0].ElapsedSinceSessionStartMs);
            Assert.AreEqual(TimeSpan.Zero, tracker.Events[0].ObservedAtUtc.Offset);
            Assert.AreEqual(1, tracker.Events[1].Sequence);
            Assert.AreEqual(2000, tracker.Events[1].ElapsedSinceSessionStartMs);
        }

        private sealed class FixedTimeSource : IClientTimeSource
        {
            public FixedTimeSource(long frequency) { MonotonicFrequency = frequency; CurrentUtc = DateTimeOffset.UnixEpoch; }
            public long Timestamp { get; set; }
            public DateTimeOffset CurrentUtc { get; set; }
            public long GetMonotonicTimestamp() { return Timestamp; }
            public long MonotonicFrequency { get; private set; }
            public DateTimeOffset UtcNow { get { return CurrentUtc; } }
        }
    }
}
