using System;
using System.Collections;
using System.Collections.Generic;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.EyeCare;
using EsportsTraining.Client.Persistence;
using LitMotion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication : MonoBehaviour
    {
        private static readonly Color BackgroundColor = new Color(0.055f, 0.075f, 0.10f, 1f);
        private static readonly Color PanelColor = new Color(0.10f, 0.13f, 0.17f, 1f);
        private static readonly Color AccentColor = new Color(0.22f, 0.66f, 0.91f, 1f);
        private static readonly Color MutedColor = new Color(0.63f, 0.69f, 0.75f, 1f);

        private readonly PageFlow _flow = new PageFlow();
        private ClientSettingsStore _settingsStore;
        private ClientSettings _settings;
        private string _settingsLoadWarning;
        private ApiClient _api;
        private IAccessTokenProvider _tokenProvider;
        private Canvas _canvas;
        private CanvasGroup _loginGroup;
        private CanvasGroup _homeGroup;
        private CanvasGroup _configGroup;
        private CanvasGroup _settingsGroup;
        private InputField _apiUrlInput;
        private Text _loginStatus;
        private Text _serviceStatus;
        private Text _configurationSummary;
        private Text _configurationList;
        private Text _settingsError;
        private Button _signInButton;
        private Button _registerButton;
        private Coroutine _readinessRequest;
        private Coroutine _configurationRequest;
        private Coroutine _loginRequest;
        private MutableAccessTokenProvider _mutableTokenProvider;
        private bool _requireInteractiveLogin;
        private MotionHandle _pageEnterMotion;
        private MotionHandle _pageExitMotion;
        private MotionHandle _overlayMotion;
        private readonly Dictionary<CanvasGroup, List<MotionHandle>> _controlMotions = new Dictionary<CanvasGroup, List<MotionHandle>>();

        private void Start()
        {
            BuildInterface();

            _settingsStore = new ClientSettingsStore(System.IO.Path.Combine(Application.persistentDataPath, "client-settings.json"));
            try
            {
                _settings = _settingsStore.Load();
            }
            catch (Exception exception)
            {
                _settings = new ClientSettings();
                _settingsLoadWarning = "Saved settings could not be restored; defaults are active. " + exception.Message;
                _serviceStatus.text = _settingsLoadWarning;
            }
            var developmentToken = Environment.GetEnvironmentVariable("ESPORTS_TRAINING_ACCESS_TOKEN");
            if (string.IsNullOrWhiteSpace(developmentToken))
            {
                _mutableTokenProvider = new MutableAccessTokenProvider();
                _tokenProvider = _mutableTokenProvider;
            }
            else
            {
                _tokenProvider = new StaticAccessTokenProvider(developmentToken);
            }
            ApplyDisplaySettings();
            _api = new ApiClient(_settings.ApiBaseUrl, _tokenProvider);
            _apiUrlInput.text = _settings.ApiBaseUrl;
            InitializeTrainingWorkflow();
            if (!string.IsNullOrWhiteSpace(developmentToken))
            {
                SetGroupVisible(_loginGroup, false);
                SetGroupVisible(_homeGroup, true);
                AnimateControls(_homeGroup, true);
                RefreshServiceAndConfigurations();
                StartCoroutine(SynchronizeAuthenticatedEyeCare());
            }
        }

        private void Update() { UpdateTrainingWorkflow(); UpdateLetterboxBars(); }
        private void OnApplicationFocus(bool focused) { if (!focused) PauseForFocusLoss(); }
        private void OnApplicationPause(bool paused) { if (paused) PauseForFocusLoss(); }
        private void OnApplicationQuit()
        {
            PreserveInterruptedRound();
            if (_eyeCareState != null && !string.IsNullOrEmpty(_accountKey))
            {
                EyeCareRules.RecordApplicationClose(_eyeCareState, _clock.UtcNow);
                try { _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState); }
                catch (Exception exception) { Debug.LogError("Could not save eye-care close time: " + exception.Message); }
            }
        }

        private void OnDestroy()
        {
            if (_pageEnterMotion.IsActive()) _pageEnterMotion.Cancel();
            if (_pageExitMotion.IsActive()) _pageExitMotion.Cancel();
            if (_overlayMotion.IsActive()) _overlayMotion.Cancel();
            CancelAllControlMotions();
            DisposeArena();
        }

        private void BuildInterface()
        {
            EnsureEventSystem();
            var canvasObject = new GameObject("Startup Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;

            var background = CreateRect("Shared Interface Background", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var backgroundImage = SetImage(background.gameObject, BackgroundColor);
            backgroundImage.raycastTarget = false;
            background.SetAsFirstSibling();

            _loginGroup = BuildLoginPage(canvasObject.transform);
            _homeGroup = BuildHomePage(canvasObject.transform);
            _configGroup = BuildConfigurationPage(canvasObject.transform);
            _settingsGroup = BuildSettingsPage(canvasObject.transform);
            BuildTrainingWorkflow(canvasObject.transform);
            BuildLetterboxBars(canvasObject.transform);
            SetGroupVisible(_loginGroup, true);
            SetGroupVisible(_homeGroup, false);
            SetGroupVisible(_configGroup, false);
            SetGroupVisible(_settingsGroup, false);
        }

        private CanvasGroup BuildLoginPage(Transform parent)
        {
            var page = CreateRect("Login Page", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var group = page.gameObject.AddComponent<CanvasGroup>();
            var card = CreateRect("Login Card", page, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(620f, 420f), Vector2.zero);
            SetImage(card.gameObject, PanelColor);
            CreateText(card, "Sign in to continue", 26, FontStyle.Bold, Color.white, new Vector2(0f, 105f), new Vector2(500f, 52f), TextAnchor.MiddleCenter);
            _loginStatus = CreateText(card, "Use your Keycloak account to access training.", 16, FontStyle.Normal, MutedColor, new Vector2(0f, 45f), new Vector2(520f, 72f), TextAnchor.MiddleCenter);
            _signInButton = CreateButton(card, "Sign in with Keycloak", new Vector2(0f, -45f), new Vector2(380f, 54f), AccentColor, SignInWithKeycloak);
            _registerButton = CreateButton(card, "Create account", new Vector2(0f, -115f), new Vector2(380f, 50f), new Color(.18f, .23f, .29f), RegisterWithKeycloak);
            CreateButton(card, "Exit", new Vector2(0f, -182f), new Vector2(220f, 42f), new Color(.18f, .23f, .29f), ExitApplication);
            return group;
        }

        private CanvasGroup BuildHomePage(Transform parent)
        {
            var page = CreateRect("Home Page", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var group = page.gameObject.AddComponent<CanvasGroup>();
            CreateText(page, "ESPORTS TRAINING ANALYSIS", 34, FontStyle.Bold, Color.white, new Vector2(0f, 250f), new Vector2(1000f, 70f), TextAnchor.MiddleCenter);
            CreateText(page, "Training client", 19, FontStyle.Normal, MutedColor, new Vector2(0f, 205f), new Vector2(700f, 36f), TextAnchor.MiddleCenter);

            var card = CreateRect("Home Card", page, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(620f, 450f), Vector2.zero);
            SetImage(card.gameObject, PanelColor);
            CreateText(card, "Service status", 18, FontStyle.Bold, Color.white, new Vector2(0f, 155f), new Vector2(500f, 34f), TextAnchor.MiddleCenter);
            _serviceStatus = CreateText(card, "Waiting for API...", 16, FontStyle.Normal, MutedColor, new Vector2(0f, 113f), new Vector2(520f, 42f), TextAnchor.MiddleCenter);
            _configurationSummary = CreateText(card, "Training configurations have not been loaded.", 15, FontStyle.Normal, MutedColor, new Vector2(0f, 66f), new Vector2(520f, 44f), TextAnchor.MiddleCenter);
            CreateButton(card, "View training configurations", new Vector2(0f, 0f), new Vector2(390f, 54f), AccentColor, OpenConfigurations);
            CreateButton(card, "Settings", new Vector2(0f, -72f), new Vector2(390f, 50f), new Color(0.18f, 0.23f, 0.29f, 1f), OpenSettings);
            CreateButton(card, "Refresh service status", new Vector2(0f, -138f), new Vector2(390f, 50f), new Color(0.18f, 0.23f, 0.29f, 1f), RefreshServiceAndConfigurations);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _eyeCareRestPreviewButton = CreateButton(card, "DEV: Eye-care rest preview (1s)", new Vector2(-100f, -198f), new Vector2(300f, 42f), new Color(.48f, .35f, .18f), StartDeveloperEyeCareRestPreview);
            CreateButton(card, "Exit", new Vector2(205f, -198f), new Vector2(160f, 42f), new Color(0.18f, 0.23f, 0.29f, 1f), ExitApplication);
#else
            CreateButton(card, "Exit", new Vector2(0f, -198f), new Vector2(220f, 42f), new Color(0.18f, 0.23f, 0.29f, 1f), ExitApplication);
#endif
            CreateText(page, "The client communicates with the service over HTTPS. It never connects to PostgreSQL directly.", 13, FontStyle.Normal, MutedColor, new Vector2(0f, -320f), new Vector2(1000f, 34f), TextAnchor.MiddleCenter);
            return group;
        }

        private CanvasGroup BuildConfigurationPage(Transform parent)
        {
            var page = CreateRect("Configuration Page", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var group = page.gameObject.AddComponent<CanvasGroup>();
            var card = CreateRect("Configuration Card", page, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1000f, 760f), Vector2.zero);
            SetImage(card.gameObject, PanelColor);
            CreateButton(card, "Back", new Vector2(-410f, 335f), new Vector2(150f, 48f), new Color(0.18f, 0.23f, 0.29f, 1f), GoHome);
            CreateText(card, "Training configurations", 28, FontStyle.Bold, Color.white, new Vector2(0f, 335f), new Vector2(620f, 60f), TextAnchor.MiddleCenter);
            _configurationList = CreateText(card, "Loading configurations...", 17, FontStyle.Normal, MutedColor, new Vector2(0f, 275f), new Vector2(880f, 55f), TextAnchor.UpperCenter);
            _configurationList.horizontalOverflow = HorizontalWrapMode.Wrap;
            _configurationList.verticalOverflow = VerticalWrapMode.Truncate;
            BuildTrainingSetupControls(card);
            CreateButton(card, "Refresh", new Vector2(180f, -340f), new Vector2(220f, 48f), new Color(0.18f, 0.23f, 0.29f, 1f), RefreshConfigurations);
            return group;
        }

        private CanvasGroup BuildSettingsPage(Transform parent)
        {
            var overlay = CreateRect("Settings Page", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            SetImage(overlay.gameObject, BackgroundColor);
            var group = overlay.gameObject.AddComponent<CanvasGroup>();
            var card = CreateRect("Settings Card", overlay, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1000f, 820f), Vector2.zero);
            SetImage(card.gameObject, PanelColor);
            CreateText(card, "Client settings", 27, FontStyle.Bold, Color.white, new Vector2(0f, 365f), new Vector2(800f, 54f), TextAnchor.MiddleCenter);
            CreateText(card, "Display, training input and service settings", 15, FontStyle.Normal, MutedColor, new Vector2(0f, 325f), new Vector2(800f, 30f), TextAnchor.MiddleCenter);
            BuildSettingsEntries(card);
            _settingsError = CreateText(card, "", 13, FontStyle.Normal, new Color(1f, 0.48f, 0.39f, 1f), new Vector2(0f, -330f), new Vector2(850f, 36f), TextAnchor.MiddleCenter);
            CreateButton(card, "Save", new Vector2(-145f, -375f), new Vector2(230f, 50f), AccentColor, SaveSettings);
            CreateButton(card, "Back", new Vector2(145f, -375f), new Vector2(230f, 50f), new Color(0.18f, 0.23f, 0.29f, 1f), CloseSettings);
            return group;
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystem.transform.SetParent(transform, false);
        }

        private void RefreshServiceAndConfigurations()
        {
            if (!IsAuthenticated()) return;
            if (_api == null) return;
            RefreshReadiness();
            RefreshConfigurations();
        }

        private void RefreshReadiness()
        {
            if (_readinessRequest != null) StopCoroutine(_readinessRequest);
            _serviceStatus.text = "Checking API and database readiness...";
            _readinessRequest = StartCoroutine(_api.CheckReadiness(
                () => { _serviceStatus.text = "API and database are ready."; _readinessRequest = null; },
                error => { _serviceStatus.text = "Service is unavailable (" + error.StatusCode + "): " + error.Message; _readinessRequest = null; }));
        }

        private bool IsAuthenticated()
        {
            return _tokenProvider != null && !string.IsNullOrWhiteSpace(_tokenProvider.GetAccessToken());
        }

        private void RefreshConfigurations()
        {
            if (!IsAuthenticated()) return;
            if (_api == null || _loginRequest != null) return;
            if (_configurationRequest != null) StopCoroutine(_configurationRequest);
            _configurationList.text = "Loading configurations...";
            _configurationSummary.text = "Loading published training configurations...";
            _configurationRequest = StartCoroutine(_api.GetTrainingConfigurations(
                configurations =>
                {
                    _configurationRequest = null;
                    InstallConfigurations(configurations);
                    if (configurations == null || configurations.Length == 0)
                    {
                        _configurationList.text = "No standard configurations are published yet.\n\nThis is expected until training parameters are finalized.";
                        _configurationSummary.text = "No standard configurations have been published.";
                        return;
                    }

                    var lines = new List<string>();
                    foreach (var item in configurations)
                    {
                        lines.Add(item.ExerciseType + "  |  " + item.EndConditionType + " " + item.EndConditionValue + "  |  " + item.Version);
                    }
                    _configurationList.text = "Select a published preset below, or customize it for local-only results.";
                    _configurationSummary.text = configurations.Length + " published configuration(s) available.";
                },
                error =>
                {
                    _configurationRequest = null;
                    _configurationList.text = error.StatusCode == 401
                        ? "Create an account or sign in with Keycloak. For development, you can also set ESPORTS_TRAINING_ACCESS_TOKEN before starting Unity.\n\n" + error.Message
                        : "Could not load configurations.\n" + error.Message;
                    _configurationSummary.text = "Configuration request failed (" + error.StatusCode + ").";
                }));
        }

        private void SignInWithKeycloak()
        {
            AuthenticateWithKeycloak(false);
        }

        private void RegisterWithKeycloak()
        {
            AuthenticateWithKeycloak(true);
        }

        private void AuthenticateWithKeycloak(bool register)
        {
            if (_loginRequest != null) return;
            if (_configurationRequest != null)
            {
                StopCoroutine(_configurationRequest);
                _configurationRequest = null;
            }
            _signInButton.interactable = false;
            _registerButton.interactable = false;
            _loginStatus.text = register
                ? "Create your account in the browser. Registration will sign you in and return you to the client."
                : "A browser window will open for Keycloak login. Complete login there and return to the client.";

            var authority = Environment.GetEnvironmentVariable("ESPORTS_TRAINING_OIDC_AUTHORITY");
            if (string.IsNullOrWhiteSpace(authority)) authority = "https://localhost:8443/realms/esports";
            var clientId = Environment.GetEnvironmentVariable("ESPORTS_TRAINING_OIDC_CLIENT_ID");
            if (string.IsNullOrWhiteSpace(clientId)) clientId = "esports-training-client";
            var redirectPortText = Environment.GetEnvironmentVariable("ESPORTS_TRAINING_OIDC_REDIRECT_PORT");
            int redirectPort;
            if (!int.TryParse(redirectPortText, out redirectPort)) redirectPort = 49152;

            var login = new OidcPkceLogin(authority, clientId, redirectPort);
            Action<string> onSuccess = token =>
            {
                CompleteAuthentication();
                _requireInteractiveLogin = false;
                if (_mutableTokenProvider == null)
                {
                    _mutableTokenProvider = new MutableAccessTokenProvider();
                    _tokenProvider = _mutableTokenProvider;
                    _api = new ApiClient(_settings.ApiBaseUrl, _tokenProvider);
                }
                _mutableTokenProvider.SetAccessToken(token);
                InvalidateAccount();
                _loginGroup.gameObject.SetActive(false);
                SetGroupVisible(_homeGroup, true);
                AnimateControls(_homeGroup, true);
                RefreshServiceAndConfigurations();
                StartCoroutine(SynchronizeAuthenticatedEyeCare());
            };
            Action<string> onFailure = error =>
            {
                CompleteAuthentication();
                _loginStatus.text = (register ? "Account registration failed. " : "Keycloak login failed. ") + error;
            };
            _loginRequest = StartCoroutine(register
                ? login.Register(onSuccess, onFailure)
                : login.Login(_requireInteractiveLogin, onSuccess, onFailure));
        }

        private void CompleteAuthentication()
        {
            _loginRequest = null;
            _signInButton.interactable = true;
            _registerButton.interactable = true;
        }

        private IEnumerator SynchronizeAuthenticatedEyeCare()
        {
            bool account = false;
            yield return EnsureAccount(value => account = value);
            if (!account || _eyeCareState == null) yield break;
            yield return SynchronizeEyeCare(0, _ => { });
        }

        private static void ExitApplication()
        {
            Application.Quit();
        }

        private void OpenConfigurations()
        {
            if (!IsAuthenticated()) return;
            if (!_flow.TryNavigate(AppPage.TrainingSetup)) return;
            SetPage(_homeGroup, _configGroup);
        }

        private void GoHome()
        {
            if (!_flow.TryNavigate(AppPage.Home)) return;
            SetPage(_configGroup, _homeGroup);
        }

        private void SetPage(CanvasGroup outgoing, CanvasGroup incoming)
        {
            if (_pageEnterMotion.IsActive()) _pageEnterMotion.Cancel();
            if (_pageExitMotion.IsActive()) _pageExitMotion.Cancel();
            CancelControlMotions(outgoing);
            CancelControlMotions(incoming);

            // Activate the incoming page before binding control animations. LitMotion motions
            // attached to inactive controls may be cancelled before their first update.
            incoming.gameObject.SetActive(true);
            incoming.alpha = 0f;
            incoming.interactable = true;
            incoming.blocksRaycasts = true;
            AnimateControls(outgoing, false);
            AnimateControls(incoming, true);
            _pageEnterMotion = LMotion.Create(0f, 1f, 0.28f).WithEase(Ease.OutCubic)
                .Bind(value => incoming.alpha = value).AddTo(this);
            outgoing.interactable = false;
            outgoing.blocksRaycasts = false;
            _pageExitMotion = LMotion.Create(outgoing.alpha, 0f, 0.32f).WithEase(Ease.OutCubic)
                .WithOnComplete(() => outgoing.gameObject.SetActive(false))
                .Bind(value => outgoing.alpha = value).AddTo(this);
        }

        private void OpenSettings()
        {
            if (!IsAuthenticated()) return;
            _capturingKey = false;
            _exitKeyDraft = _settings.ExitKey;
            _sensitivityDraft = _settings.MouseSensitivity;
            _apiUrlInput.text = _settings.ApiBaseUrl;
            RefreshEyeCareSettingsView();
            SelectSettingsValues();
            NavigateTo(AppPage.Settings);
        }

        private void CloseSettings()
        {
            _capturingKey = false;
            if (_flow.CurrentPage != AppPage.Settings) return;
            NavigateTo(AppPage.Home);
        }

        private void CancelControlMotions(CanvasGroup owner)
        {
            List<MotionHandle> motions;
            if (!_controlMotions.TryGetValue(owner, out motions)) return;
            foreach (var motion in motions)
            {
                if (motion.IsActive()) motion.Cancel();
            }
            _controlMotions.Remove(owner);
        }

        private void CancelAllControlMotions()
        {
            var owners = new List<CanvasGroup>(_controlMotions.Keys);
            foreach (var owner in owners) CancelControlMotions(owner);
        }

        private void AnimateControls(CanvasGroup page, bool entering)
        {
            CancelControlMotions(page);
            var motions = new List<MotionHandle>();
            _controlMotions[page] = motions;
            var controls = page.GetComponentsInChildren<Selectable>(true);
            for (var index = 0; index < controls.Length; index++)
            {
                var control = controls[index];
                var group = control.GetComponent<CanvasGroup>();
                if (group == null) group = control.gameObject.AddComponent<CanvasGroup>();

                if (entering)
                {
                    group.alpha = 0f;
                    group.interactable = false;
                    group.blocksRaycasts = false;
                }
                else
                {
                    group.interactable = false;
                    group.blocksRaycasts = false;
                }

                var targetAlpha = entering ? 1f : 0f;
                var delay = entering ? Mathf.Min(index * 0.025f, 0.06f) : 0f;
                var motion = LMotion.Create(group.alpha, targetAlpha, 0.18f)
                    .WithDelay(delay)
                    .WithEase(Ease.OutCubic)
                    .WithOnComplete(() =>
                    {
                        group.alpha = targetAlpha;
                        group.interactable = entering;
                        group.blocksRaycasts = entering;
                    })
                    .Bind(value => group.alpha = value)
                    .AddTo(control);
                motions.Add(motion);
            }
        }

        private void SaveSettings()
        {
            if (_savingSettings) return;
            StartCoroutine(SaveSettingsRoutine());
        }

        private bool _savingSettings;
        private IEnumerator SaveSettingsRoutine()
        {
            _savingSettings = true;
            yield return SaveSettingsWithEyeCare();
            _savingSettings = false;
        }

                private static void SetGroupVisible(CanvasGroup group, bool visible)
        {
            group.alpha = visible ? 1f : 0f;
            group.interactable = visible;
            group.blocksRaycasts = visible;
            group.gameObject.SetActive(visible);
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Vector2 position)
        {
            var item = new GameObject(name, typeof(RectTransform));
            item.transform.SetParent(parent, false);
            var rect = item.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }

        private static Text CreateText(Transform parent, string value, int fontSize, FontStyle style, Color color, Vector2 position, Vector2 size, TextAnchor alignment)
        {
            var rect = CreateRect("Text", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), size, position);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = fontSize;
            text.supportRichText = false;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static Button CreateButton(Transform parent, string label, Vector2 position, Vector2 size, Color color, UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(label + " Button", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), size, position);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            CreateText(rect, label, 17, FontStyle.Bold, Color.white, Vector2.zero, size - new Vector2(20f, 8f), TextAnchor.MiddleCenter);
            var colors = button.colors;
            colors.highlightedColor = new Color(Mathf.Min(1f, color.r + 0.12f), Mathf.Min(1f, color.g + 0.12f), Mathf.Min(1f, color.b + 0.12f), 1f);
            colors.pressedColor = new Color(color.r * 0.8f, color.g * 0.8f, color.b * 0.8f, 1f);
            button.colors = colors;
            return button;
        }

        private static InputField CreateInputField(Transform parent, Vector2 position, Vector2 size)
        {
            var rect = CreateRect("API URL Input", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), size, position);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.06f, 0.08f, 0.11f, 1f);
            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = image;
            field.lineType = InputField.LineType.SingleLine;
            var text = CreateText(rect, "Input Text", 16, FontStyle.Normal, Color.white, Vector2.zero, size - new Vector2(28f, 8f), TextAnchor.MiddleLeft);
            var placeholder = CreateText(rect, "Placeholder", 16, FontStyle.Italic, MutedColor, Vector2.zero, size - new Vector2(28f, 8f), TextAnchor.MiddleLeft);
            placeholder.text = "https://localhost:5080";
            field.textComponent = text;
            field.placeholder = placeholder;
            return field;
        }

        private static Image SetImage(GameObject target, Color color)
        {
            var image = target.AddComponent<Image>();
            image.color = color;
            return image;
        }
    }
}
