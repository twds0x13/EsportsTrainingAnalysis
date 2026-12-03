using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EsportsTraining.Client.Core;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Persistence;
using EsportsTraining.Client.Training;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace EsportsTraining.Client.Tests
{
    public sealed class TrainingLoopLiveTests
    {
        private InputSettings.BackgroundBehavior _oldBackground;
#if UNITY_EDITOR
  private InputSettings.EditorInputBehaviorInPlayMode _oldEditorInput;
#endif
        private Mouse _testMouse;
        [SetUp]
        public void ConfigureUnattendedInput()
        {
            _oldBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
   _oldEditorInput=InputSystem.settings.editorInputBehaviorInPlayMode;
   InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _testMouse = InputSystem.AddDevice<Mouse>(); InputSystem.EnableDevice(_testMouse); _testMouse.MakeCurrent();
        }
        [TearDown]
        public void RestoreInput()
        {
            if (_testMouse != null) InputSystem.RemoveDevice(_testMouse);
            InputSystem.settings.backgroundBehavior = _oldBackground;
#if UNITY_EDITOR
   InputSystem.settings.editorInputBehaviorInPlayMode=_oldEditorInput;
#endif
        }
        [UnityTearDown]
        public IEnumerator ReleaseCompletedNativeOperationsBeforeEditorShutdown()
        {
            yield return null;
            // Unity 2022 native async-operation finalizers need the play-mode managers to remain alive.
            GC.Collect(); GC.WaitForPendingFinalizers();
            yield return null;
        }
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static T Field<T>(object o, string n) { return (T)o.GetType().GetField(n, Private).GetValue(o); }
        private static object Call(object o, string n, params object[] a) { return o.GetType().GetMethod(n, Private).Invoke(o, a); }
        private static IEnumerator WaitUntilReady(Func<bool> check, string reason, float seconds = 35)
        { var deadline = Time.realtimeSinceStartup + seconds; while (!check() && Time.realtimeSinceStartup < deadline) yield return null; Assert.IsTrue(check(), reason); }
        private static IEnumerator Capture(string name)
        {
            var directory = Environment.GetEnvironmentVariable("ESPORTS_TRAINING_TEST_ARTIFACTS"); if (string.IsNullOrWhiteSpace(directory)) yield break;
            yield return null;
            var camera = Camera.main; var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>();
            var arena = Field<FixedTargetArena>(app, "_arena"); if (arena != null) camera = arena.View;
            var canvas = app.GetComponentInChildren<Canvas>(); var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; var oldDistance = canvas.planeDistance;
            var rt = new RenderTexture(1600, 900, 24); var texture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            var oldActive = RenderTexture.active; var oldTarget = camera.targetTexture; var oldMask = camera.cullingMask; camera.cullingMask = -1;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f;
            camera.targetTexture = rt; Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); texture.Apply(); File.WriteAllBytes(Path.Combine(directory, name + ".png"), texture.EncodeToPNG());
            camera.targetTexture = oldTarget; camera.cullingMask = oldMask; RenderTexture.active = oldActive; canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldDistance;
            UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(texture); yield return null;
        }
        [UnityTest]
        public IEnumerator OnlineCountRunSavesUploadsAndDisplaysHistoryAndRankings()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ESPORTS_TRAINING_ACCESS_TOKEN"))) Assert.Ignore("Set an isolated live-test account token to run the local-stack end-to-end test.");
            yield return SceneManager.LoadSceneAsync("Startup"); yield return null;
            var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>();
            yield return WaitUntilReady(() => Field<List<TrainingConfigurationResponse>>(app, "_fixedConfigurations").Count == 2, "Published trial presets must load");
            Call(app, "OpenConfigurations"); yield return new WaitForSecondsRealtime(.8f);
            var presets = Field<List<TrainingConfigurationResponse>>(app, "_fixedConfigurations");
            Field<Dropdown>(app, "_presetDropdown").value = presets.FindIndex(c => c.EndConditionType == "TargetCount");
            yield return Capture("training-setup");
            Call(app, "StartSelectedTraining");
            yield return WaitUntilReady(() => !Field<bool>(app, "_creating"), "Session creation must return");
            yield return Capture("training-created");
            Assert.IsNotNull(Field<FixedTargetRound>(app, "_round"), Field<Text>(app, "_setupHint").text + " / " + Field<Text>(app, "_configurationList").text);
            yield return WaitUntilReady(() => Field<FixedTargetRound>(app, "_round").Started, "Preparation must complete. " + Field<Text>(app, "_setupHint").text);
            var round = Field<FixedTargetRound>(app, "_round"); var arena = Field<FixedTargetArena>(app, "_arena");
            Assert.IsFalse(round.PauseOccurred, "The unattended test must not be focus-paused");
            yield return Capture("training-arena");
            // Real mouse button states exercise Update, circular hit testing, target refresh, and automatic completion.
            var mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>(); Assert.IsNotNull(mouse);
            for (var hit = 0; hit < 30; hit++)
            {
                var target = Field<Transform>(arena, "_target"); var direction = target.position - arena.View.transform.position;
                var yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg; var pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
                arena.Look(new Vector2(yaw - Field<float>(arena, "_yaw"), Field<float>(arena, "_pitch") - pitch), 1);
                Assert.IsTrue(arena.IsAimOnTarget(), "Crosshair must intersect the visible circular face");
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left)); InputSystem.Update(); Assert.IsTrue(mouse.leftButton.wasPressedThisFrame); Call(app, "UpdateTrainingWorkflow"); yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState()); InputSystem.Update(); yield return null;
                Assert.AreEqual(hit + 1, round.Hits, "Real input must count one hit per press");
            }
            yield return WaitUntilReady(() => Field<LocalSessionRecord>(app, "_lastRecord")?.SyncStatus == "Uploaded", "Result must upload");
            var record = Field<LocalSessionRecord>(app, "_lastRecord"); Assert.AreEqual(30, record.Submission.ValidClickCount);
            Assert.AreEqual("GlobalEligible", record.Session.RankingScope); Assert.AreEqual("Valid", record.Session.ResultValidity);
            var store = Field<LocalSessionFileStore>(app, "_sessionStore"); var saved = store.Load(record.AccountKey, record.SessionId);
            Assert.AreEqual("Uploaded", saved.SyncStatus); Assert.IsTrue(saved.Submission.ExerciseMetrics.ContainsKey("averageClickIntervalMs"));
            yield return Capture("training-result");
            Call(app, "OpenHistory"); yield return WaitUntilReady(() => Field<RectTransform>(app, "_historyRows").childCount > 0, "History rows");
            yield return Capture("training-history");
            Call(app, "NavigateTo", AppPage.Home); Call(app, "OpenLeaderboards");
            Field<Dropdown>(app, "_boardConfigDropdown").value = presets.FindIndex(c => c.EndConditionType == "TargetCount");
            Call(app, "LoadLeaderboard", false); yield return WaitUntilReady(() => Field<RectTransform>(app, "_boardRows").childCount > 0, "Global ranking must include the new standard run");
            yield return Capture("training-leaderboard");
            // Recover a lost HTTP confirmation without duplicating or changing the stored result.
            var submittedAt = record.Session.ResultSubmittedAtUtc;
            record.SyncStatus = "Failed"; store.Save(record); Call(app, "UploadRecord", record, (Action)null);
            yield return WaitUntilReady(() => record.SyncStatus == "Uploaded", "Idempotent retry must recover server confirmation");
            Assert.AreEqual(submittedAt, record.Session.ResultSubmittedAtUtc);
            // A second run exits early. It must persist but stay out of rankings.
            Call(app, "NavigateTo", AppPage.Home); Call(app, "OpenConfigurations"); yield return new WaitForSecondsRealtime(.8f);
            Call(app, "StartSelectedTraining"); yield return WaitUntilReady(() => Field<FixedTargetArena>(app, "_arena") != null, "Second run must create");
            var settings = Field<ClientSettings>(app, "_settings"); settings.ExitKey = "F8";
            var keyboard = InputSystem.AddDevice<Keyboard>(); InputSystem.EnableDevice(keyboard);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F8)); InputSystem.Update(); Call(app, "UpdateTrainingWorkflow");
            Assert.IsTrue(GameObject.Find("Pause Overlay").activeSelf, "Rebound exit key must pause");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update();
            Call(app, "ResumeTraining");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape)); InputSystem.Update(); Call(app, "UpdateTrainingWorkflow");
            Assert.IsTrue(GameObject.Find("Pause Overlay").activeSelf, "Escape remains an emergency fallback");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update(); InputSystem.RemoveDevice(keyboard);
            settings.ExitKey = "Escape"; yield return Capture("training-pause");
            Call(app, "EndEarly"); yield return WaitUntilReady(() => Field<LocalSessionRecord>(app, "_lastRecord")?.SyncStatus == "Uploaded", "Early exit result upload");
            record = Field<LocalSessionRecord>(app, "_lastRecord"); Assert.AreEqual("Invalid", record.Session.ResultValidity); Assert.Contains("Paused", record.Session.InvalidReasonCodes);
            Assert.IsNull(record.Session.RankingScope);
            // Custom parameter group + observed disconnection + actual failed upload, then recovery.
            Call(app, "NavigateTo", AppPage.Home); Call(app, "OpenConfigurations"); yield return new WaitForSecondsRealtime(.4f);
            Field<Toggle>(app, "_customToggle").isOn = true; Field<InputField>(app, "_endValueInput").text = "20";
            Field<InputField>(app, "_diameterInput").text = "1.2"; Call(app, "StartSelectedTraining");
            yield return WaitUntilReady(() => Field<FixedTargetRound>(app, "_round") != null && Field<FixedTargetArena>(app, "_arena") != null && Field<FixedTargetRound>(app, "_round").Started, "Custom run must start");
            round = Field<FixedTargetRound>(app, "_round"); arena = Field<FixedTargetArena>(app, "_arena");
            var tracker = Field<EsportsTraining.Client.Session.ConnectivityLogTracker>(app, "_connectivity");
            var elapsed = (long)Call(app, "Elapsed", Field<long>(app, "_roundStartStamp"));
            tracker.Observe(EsportsTraining.Client.Session.ConnectivityState.Disconnected, elapsed, DateTimeOffset.UtcNow);
            var originalApi = Field<ApiClient>(app, "_api");
            app.GetType().GetField("_api", Private).SetValue(app, new ApiClient("https://127.0.0.1:1", Field<IAccessTokenProvider>(app, "_tokenProvider"), 1));
            yield return HitRemaining(app, round, arena, 20);
            yield return WaitUntilReady(() => Field<LocalSessionRecord>(app, "_lastRecord")?.SyncStatus == "Failed", "Upload failure must persist locally");
            record = Field<LocalSessionRecord>(app, "_lastRecord"); Assert.AreEqual("custom", record.ConfigurationVersion); Assert.IsFalse(record.Submission.PauseOccurred);
            Assert.AreEqual("Failed", store.Load(record.AccountKey, record.SessionId).SyncStatus);
            app.GetType().GetField("_api", Private).SetValue(app, originalApi); Call(app, "UploadRecord", record, (Action)null);
            yield return WaitUntilReady(() => record.SyncStatus == "Uploaded", "Manual retry after reconnection");
            Assert.AreEqual("Valid", record.Session.ResultValidity); Assert.AreEqual("LocalOnly", record.Session.RankingScope);
            Call(app, "NavigateTo", AppPage.Home); Call(app, "OpenLeaderboards"); Field<Dropdown>(app, "_boardScopeDropdown").value = 1;
            var board = Field<Dropdown>(app, "_boardConfigDropdown"); Assert.Greater(board.options.Count, 2, "Custom parameter groups must be selectable locally");
            board.value = board.options.Count - 1; Call(app, "LoadLeaderboard", false);
            yield return WaitUntilReady(() => Field<RectTransform>(app, "_boardRows").childCount > 0, "Valid custom record must appear on its local group");
            yield return Capture("training-local-leaderboard");
            // Full real-time countdown verifies that frame pacing cannot inflate active duration.
            Call(app, "NavigateTo", AppPage.Home); Call(app, "OpenConfigurations"); yield return new WaitForSecondsRealtime(.4f);
            Field<Toggle>(app, "_customToggle").isOn = false;
            Field<Dropdown>(app, "_presetDropdown").value = presets.FindIndex(c => c.EndConditionType == "Countdown"); Call(app, "StartSelectedTraining");
            yield return WaitUntilReady(() => Field<FixedTargetArena>(app, "_arena") != null, "Countdown must create");
            yield return WaitUntilReady(() => Field<FixedTargetArena>(app, "_arena") == null, "Full 60-second round must finish", 80);
            yield return WaitUntilReady(() => Field<LocalSessionRecord>(app, "_lastRecord")?.SyncStatus == "Uploaded", "Countdown result upload");
            record = Field<LocalSessionRecord>(app, "_lastRecord"); Assert.AreEqual(60000, record.Submission.ActiveDurationMs);
            Assert.AreEqual("GlobalEligible", record.Session.RankingScope); Assert.AreEqual(0, record.Submission.ValidClickCount);
            Assert.IsEmpty(record.Submission.ExerciseMetrics);
        }
        private static IEnumerator HitRemaining(StartupApplication app, FixedTargetRound round, FixedTargetArena arena, int count)
        {
            var mouse = Mouse.current;
            for (var i = 0; i < count; i++)
            {
                var direction = Field<Transform>(arena, "_target").position - arena.View.transform.position;
                var yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg; var pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
                arena.Look(new Vector2(yaw - Field<float>(arena, "_yaw"), Field<float>(arena, "_pitch") - pitch), 1);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left)); InputSystem.Update(); Call(app, "UpdateTrainingWorkflow"); yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState()); InputSystem.Update(); yield return null;
                Assert.AreEqual(i + 1, round.Hits);
            }
        }
    }
}
