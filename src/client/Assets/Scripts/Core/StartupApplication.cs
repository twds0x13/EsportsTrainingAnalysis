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
        private static readonly Color BackgroundColor = new Color32(24, 35, 43, 255);
        private static readonly Color PanelColor = new Color32(32, 47, 57, 255);
        private static readonly Color AccentColor = new Color32(139, 182, 255, 255);
        private static readonly Color MutedColor = new Color32(175, 191, 204, 255);
        private static Font _uiFont;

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
                _settingsLoadWarning = "无法恢复已保存的设置，现使用默认值。" + exception.Message;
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

        private void Update() { UpdateTrainingWorkflow(); }
        private void OnApplicationFocus(bool focused) { if (!focused) PauseForFocusLoss(); }
        private void OnApplicationPause(bool paused) { if (paused) PauseForFocusLoss(); }
        private void OnApplicationQuit()
        {
            PreserveInterruptedRound();
            if (_eyeCareState != null && !string.IsNullOrEmpty(_accountKey))
            {
                EyeCareRules.RecordApplicationClose(_eyeCareState, _clock.UtcNow);
                try { _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState); }
                catch (Exception exception) { Debug.LogError("无法保存护眼关闭时间：" + exception.Message); }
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
            SetGroupVisible(_loginGroup, true);
            SetGroupVisible(_homeGroup, false);
            SetGroupVisible(_configGroup, false);
            SetGroupVisible(_settingsGroup, false);
        }

        private CanvasGroup BuildSettingsPage(Transform parent)
        {
            var group = FullPanel(parent, "Settings Page", true); var page = group.transform;
            BuildPageHeader(page, "设置");
            LeftText(page, "设置", -440, 296, 500, 58, 32);
            var card = CreateRect("Settings Card", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(1200, 650), new Vector2(0, -40));
            BuildSettingsEntries(card);
            _settingsError = LeftText(page, "", 0, -335, 1300, 50, 16, WarningColor);
            CreateButton(page, "保存", new Vector2(-180, -395), new Vector2(300, 52), AccentColor, SaveSettings);
            CreateButton(page, "返回", new Vector2(180, -395), new Vector2(300, 52), PanelColor, CloseSettings);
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
            _serviceStatus.text = "正在检查 API 和数据库是否就绪……";
            _readinessRequest = StartCoroutine(_api.CheckReadiness(
                () => { _serviceStatus.text = "API 和数据库已就绪。"; _readinessRequest = null; },
                error => { _serviceStatus.text = "服务不可用（" + error.StatusCode + "）：" + error.Message; _readinessRequest = null; }));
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
            _configurationList.text = "正在加载配置……";
            _configurationSummary.text = "正在加载已发布的训练配置……";
            _configurationRequest = StartCoroutine(_api.GetTrainingConfigurations(
                configurations =>
                {
                    _configurationRequest = null;
                    InstallConfigurations(configurations);
                    if (configurations == null || configurations.Length == 0)
                    {
                        _configurationList.text = "尚未发布标准训练配置。\n\n训练参数确定后，此处将显示可用配置。";
                        _configurationSummary.text = "尚未发布标准训练配置。";
                        return;
                    }

                    var lines = new List<string>();
                    foreach (var item in configurations)
                    {
                        lines.Add(item.ExerciseType + "  |  " + item.EndConditionType + " " + item.EndConditionValue + "  |  " + item.Version);
                    }
                    _configurationList.text = "请选择下方已发布的预设，或自定义参数（成绩仅记为本地成绩）。";
                    _configurationSummary.text = configurations.Length + " 个已发布配置可用。";
                },
                error =>
                {
                    _configurationRequest = null;
                    _configurationList.text = error.StatusCode == 401
                        ? "请创建账号或使用 Keycloak 登录。开发时也可以在启动 Unity 前设置 ESPORTS_TRAINING_ACCESS_TOKEN。\n\n" + error.Message
                        : "无法加载训练配置。\n" + error.Message;
                    _configurationSummary.text = "配置请求失败（" + error.StatusCode + "）。";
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
                ? "请在浏览器中创建账号。注册成功后将自动登录并返回客户端。"
                : "将在浏览器中完成登录。请完成后返回客户端。";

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
                _loginStatus.text = (register ? "账号注册失败。" : "Keycloak 登录失败。") + error;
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
            // Page-level transitions provide feedback; individual controls remain still.
            foreach (var control in page.GetComponentsInChildren<Selectable>(true))
            {
                var group = control.GetComponent<CanvasGroup>();
                if (group == null) continue;
                group.alpha = 1f; group.interactable = entering; group.blocksRaycasts = entering;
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
            if (_uiFont == null)
            {
                _uiFont = Resources.Load<Font>("Fonts/SourceHanSansSC-Regular");
                if (_uiFont == null) _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            text.font = _uiFont;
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
            var image = rect.gameObject.AddComponent<RoundedImage>();
            image.color = color; image.CornerRadius = 8f;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            CreateText(rect, label, 18, FontStyle.Normal, color == AccentColor ? BackgroundColor : TextColor, Vector2.zero, size - new Vector2(20f, 8f), TextAnchor.MiddleCenter);
            var colors = button.colors;
            colors.highlightedColor = new Color(Mathf.Min(1f, color.r + 0.12f), Mathf.Min(1f, color.g + 0.12f), Mathf.Min(1f, color.b + 0.12f), 1f);
            colors.pressedColor = new Color(color.r * 0.8f, color.g * 0.8f, color.b * 0.8f, 1f);
            button.colors = colors;
            return button;
        }

        private static InputField CreateInputField(Transform parent, Vector2 position, Vector2 size)
        {
            var rect = CreateRect("API URL Input", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), size, position);
            var image = rect.gameObject.AddComponent<RoundedImage>();
            image.color = PanelColor; image.CornerRadius = 8f;
            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = image;
            field.lineType = InputField.LineType.SingleLine;
            var text = CreateText(rect, "Input Text", 18, FontStyle.Normal, TextColor, Vector2.zero, size - new Vector2(28f, 8f), TextAnchor.MiddleLeft);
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
