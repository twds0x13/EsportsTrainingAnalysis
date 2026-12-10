using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EsportsTraining.Client.Core;
using EsportsTraining.Client.EyeCare;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Persistence;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace EsportsTraining.Client.Tests
{
    public sealed class UiLayoutRegressionTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static T Get<T>(StartupApplication app, string field) { return (T)typeof(StartupApplication).GetField(field, Private).GetValue(app); }
        private static void Set(StartupApplication app, string field, object value) { typeof(StartupApplication).GetField(field, Private).SetValue(app, value); }
        private static void Call(StartupApplication app, string method) { typeof(StartupApplication).GetMethod(method, Private).Invoke(app, null); }
        private static TrainingConfigurationResponse[] Configurations()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../src/server/Api/TrainingConfigurations/catalog.json"));
            var values = (JArray)JObject.Parse(File.ReadAllText(path))["configurations"];
            var result = new List<TrainingConfigurationResponse>();
            foreach (var item in values)
            {
                var value = item.ToObject<TrainingConfigurationResponse>(); value.EndConditionValue = (int)item["value"]; result.Add(value);
            }
            return result.ToArray();
        }
        private static void Install(StartupApplication app)
        {
            app.StopAllCoroutines();
            typeof(StartupApplication).GetMethod("InstallConfigurations", Private).Invoke(app, new object[] { Configurations() });
        }
        [UnityTest]
        public IEnumerator DetailedParametersScrollIndependentlyAndKeepEditedValuesWhenCollapsed()
        {
            yield return SceneManager.LoadSceneAsync("Startup"); yield return null;
            var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>(); Install(app);
            var group = Get<CanvasGroup>(app, "_configGroup"); group.gameObject.SetActive(true);
            var expanded = Get<RectTransform>(app, "_advancedPanel"); Assert.IsFalse(expanded.gameObject.activeSelf);
            var custom = Get<Toggle>(app, "_customToggle"); custom.isOn = true;
            Call(app, "ToggleAdvancedParameters"); yield return null; Canvas.ForceUpdateCanvases();
            var scroll = expanded.GetComponentInChildren<ScrollRect>(); Assert.IsNotNull(scroll); Assert.IsFalse(scroll.horizontal); Assert.IsTrue(scroll.vertical);
            Assert.IsNotNull(scroll.verticalScrollbar); Assert.Greater(scroll.content.rect.height, scroll.viewport.rect.height);
            Assert.IsFalse(Get<Text>(app, "_configurationVersion").transform.IsChildOf(scroll.content), "Configuration version must stay outside the scrolling inputs.");
            Assert.IsFalse(Get<InputField>(app, "_preparationInput").transform.IsChildOf(expanded));
            Assert.IsFalse(Get<InputField>(app, "_endValueInput").transform.IsChildOf(expanded));
            var width = Get<InputField>(app, "_widthInput"); Assert.IsTrue(width.transform.IsChildOf(scroll.content)); width.text = "7.25";
            Call(app, "ToggleAdvancedParameters"); Call(app, "ToggleAdvancedParameters"); Assert.AreEqual("7.25", width.text);
            custom.isOn = false; Assert.IsFalse(width.interactable); Assert.IsFalse(Get<InputField>(app, "_preparationInput").interactable);
            var exercise = Get<Dropdown>(app, "_exerciseDropdown"); exercise.value = 1;
            Assert.IsTrue(Get<RectTransform>(app, "_movingParameterRow").gameObject.activeSelf);
            Assert.IsFalse(Get<RectTransform>(app, "_reactionParameterRow").gameObject.activeSelf);
            exercise.value = 2;
            Assert.IsFalse(Get<RectTransform>(app, "_movingParameterRow").gameObject.activeSelf);
            Assert.IsTrue(Get<RectTransform>(app, "_reactionParameterRow").gameObject.activeSelf);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [UnityTest]
        public IEnumerator DeveloperEyeCarePreviewKeepsUnavailableResultButtonVisibleAndDisabled()
        {
            yield return SceneManager.LoadSceneAsync("Startup"); yield return null;
            var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>(); Install(app);
            Set(app, "_eyeCareState", new EyeCareLocalState { RestUntilUtc = DateTimeOffset.UtcNow.AddMinutes(5) });
            Set(app, "_developerEyeCareRestPreview", true);
            Call(app, "ShowEyeCareRest"); yield return null;
            var resultButton = Get<Button>(app, "_viewEyeCareResultButton");
            Assert.IsTrue(resultButton.gameObject.activeSelf, "The result action should remain visible during a developer-triggered rest.");
            Assert.IsFalse(resultButton.interactable, "There is no result to view in the developer preview.");
            Assert.AreEqual("把视线移开屏幕，看看远处。", Get<Text>(app, "_eyeCareStatus").text);
            StringAssert.Contains("完成休息后，可以开始下一次训练", Get<Text>(app, "_eyeCareAvailabilityNote").text);
        }
#endif
        [UnityTest]
        public IEnumerator TrainingCursorCaptureTogglesCenteredCrosshairAndRestoresPointer()
        {
            yield return SceneManager.LoadSceneAsync("Startup"); yield return null;
            var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>(); Install(app);
            var crosshair = Get<RectTransform>(app, "_trainingCrosshair");

            typeof(StartupApplication).GetMethod("CaptureCursor", Private).Invoke(app, new object[] { true });
            Assert.IsTrue(crosshair.gameObject.activeSelf);
            Assert.AreEqual(4, crosshair.childCount, "The crosshair is composed of four non-blocking line segments.");
            Assert.AreEqual(Vector2.zero, crosshair.anchoredPosition);
            Assert.IsFalse(Cursor.visible);
            for (var i = 0; i < crosshair.childCount; i++)
                Assert.IsFalse(crosshair.GetChild(i).GetComponent<Image>().raycastTarget);

            typeof(StartupApplication).GetMethod("CaptureCursor", Private).Invoke(app, new object[] { false });
            Assert.IsFalse(crosshair.gameObject.activeSelf, "Releasing the training cursor also hides the crosshair.");
            Assert.IsTrue(Cursor.visible);
        }

        [UnityTest]
        public IEnumerator ExpiredRestStaysOnPageUntilExplicitConfirmation()
        {
            yield return SceneManager.LoadSceneAsync("Startup"); yield return null;
            var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>(); Install(app);
            Set(app, "_eyeCareState", new EyeCareLocalState
            {
                RestUntilUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                RestPendingConfirmation = true
            });
            Call(app, "ShowEyeCareRest");
            Call(app, "UpdateEyeCareWorkflow"); yield return null;

            var restPage = Get<CanvasGroup>(app, "_eyeCareGroup");
            Assert.AreEqual(1f, restPage.alpha, "Elapsed time alone must not dismiss the rest page.");
            Assert.IsTrue(Get<Button>(app, "_continueRestButton").interactable);
            Assert.IsTrue(Get<EyeCareLocalState>(app, "_eyeCareState").RestPendingConfirmation);
        }

        [UnityTest]
        public IEnumerator ApprovedViewsRenderAndDeveloperActionsStayAtTheEdge()
        {
            yield return SceneManager.LoadSceneAsync("Startup"); yield return null;
            var app = GameObject.Find("Startup Application").GetComponent<StartupApplication>(); Install(app);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            foreach (var field in new[] { "_eyeCareRestPreviewButton", "_eyeCareShortenRestButton" })
            {
                var button = Get<Button>(app, field); var holder = (RectTransform)button.transform.parent;
                Assert.AreEqual("Developer actions", holder.name); Assert.AreEqual(1, holder.childCount);
                Assert.AreEqual(new Vector2(1, .5f), holder.anchorMin); Assert.AreEqual(new Vector2(1, .5f), holder.anchorMax);
            }
            Assert.IsNull(Get<CanvasGroup>(app, "_trainingGroup").transform.Find("Developer actions"));
#endif
            var s = new SubmitSessionResultRequest { StartedAtUtc = DateTimeOffset.UtcNow.AddSeconds(-19), EndedAtUtc = DateTimeOffset.UtcNow, ValidClickCount = 30, InvalidClickCount = 2, ActiveDurationMs = 18420, ExerciseMetrics = new Dictionary<string, decimal> { { "averageClickIntervalMs", 612.4m } } };
            var record = new LocalSessionRecord { ExerciseType = "FixedTarget", ConfigurationVersion = "fixed-trial-count-v1", Submission = s, SyncStatus = "Uploaded", ConfigurationSnapshot = Configurations()[0].Snapshot,
                Session = new SessionHistoryResponse { Lifecycle = "Completed", ResultValidity = "Valid", RankingScope = "GlobalEligible", ResultSubmittedAtUtc = DateTimeOffset.UtcNow } };
            typeof(StartupApplication).GetField("_lastRecord", Private).SetValue(app, record); Call(app, "RenderResult");
            Assert.IsFalse(Get<Button>(app, "_retryResultButton").gameObject.activeSelf);
            var pages = new[] { "_loginGroup", "_homeGroup", "_configGroup", "_resultGroup", "_historyGroup", "_boardGroup", "_settingsGroup", "_profileGroup", "_eyeCareGroup", "_trainingGroup", "_pauseGroup" };
            foreach (var field in pages)
            {
                foreach (var hide in pages) { var group = Get<CanvasGroup>(app, hide); group.gameObject.SetActive(false); }
                var show = Get<CanvasGroup>(app, field); show.gameObject.SetActive(true); show.alpha = 1; show.interactable = true; show.blocksRaycasts = true;
                if (field == "_configGroup" && !Get<RectTransform>(app, "_advancedPanel").gameObject.activeSelf) Call(app, "ToggleAdvancedParameters");
                yield return null; Canvas.ForceUpdateCanvases();
                yield return Capture(app, field.Trim('_'));
            }
        }
        private static IEnumerator Capture(StartupApplication app, string name)
        {
            var directory = Environment.GetEnvironmentVariable("ESPORTS_TRAINING_TEST_ARTIFACTS"); if (string.IsNullOrWhiteSpace(directory)) yield break;
            Directory.CreateDirectory(directory); var camera = Camera.main; var canvas = app.GetComponentInChildren<Canvas>();
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; var oldDistance = canvas.planeDistance;
            var oldTarget = camera.targetTexture; var active = RenderTexture.active;
            var rt = new RenderTexture(1600, 900, 24); var texture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                camera.targetTexture = rt; Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); texture.Apply(); File.WriteAllBytes(Path.Combine(directory, "ui-" + name + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget; RenderTexture.active = active; canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldDistance;
                UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }
    }
}
