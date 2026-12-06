using System;
using System.Collections.Generic;
using System.Globalization;
using LitMotion;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.EyeCare;
using UnityEngine;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication
    {
        private Dropdown _exerciseDropdown, _presetDropdown, _endConditionDropdown, _trajectoryDropdown, _boardConfigDropdown, _metricDropdown, _boardScopeDropdown;
        private Toggle _customToggle;
        private InputField _endValueInput, _diameterInput, _distanceInput, _widthInput, _heightInput, _offsetXInput, _offsetYInput;
        private InputField _preparationInput, _movingSpeedInput, _sampleIntervalInput, _hiddenWaitInput;
        private InputField _nicknameInput, _fromInput, _toInput;
        private Text _exitKeyText, _customLabel, _modeSpecificLabel, _movingSpeedLabel, _sampleIntervalLabel, _hiddenWaitLabel, _setupHint, _hud, _pauseMessage, _resultText, _historyStatus, _boardStatus, _profileStatus;
        private Button _startButton, _historyNext, _boardNext, _retryResultButton;
        private CanvasGroup _trainingGroup, _pauseGroup, _resultGroup, _historyGroup, _boardGroup, _profileGroup, _eyeCareGroup;
        private Text _eyeCareStatus, _eyeCareCountdown, _eyeCareResultBanner;
        private Button _viewEyeCareResultButton;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Button _eyeCareRestPreviewButton, _eyeCareShortenRestButton;
#endif
        private Dropdown _eyeCareIntervalDropdown;
        private bool _eyeCareRestRequired;
        private bool _eyeCareSyncRequired, _eyeCareResultVisibleDuringRest;
        private AppPage _eyeCareReturnPage = AppPage.Home;
        private EyeCareLocalState _eyeCareState;
        private EyeCareStateStore _eyeCareStore;
        private RectTransform _historyRows, _boardRows;
        private readonly List<TrainingConfigurationResponse> _boardConfigurations = new List<TrainingConfigurationResponse>();
        private readonly List<TrainingConfigurationResponse> _fixedConfigurations = new List<TrainingConfigurationResponse>();
        private readonly List<TrainingConfigurationResponse> _allConfigurations = new List<TrainingConfigurationResponse>();
        private static readonly string[] ExerciseTypes = { "FixedTarget", "MovingTarget", "ReactionTarget" };
        private string _exitKeyDraft = "Escape";
        private bool _capturingKey;
        private string _historyCursor, _boardCursor;
        private int _historyOffset, _boardLocalOffset;
        private readonly List<SessionHistoryResponse> _historyRemote = new List<SessionHistoryResponse>();

        private void BuildTrainingSetupControls(Transform card)
        {
            _exerciseDropdown = Choice(card, "Training mode", new Vector2(0, 215), new Vector2(600, 44));
            _exerciseDropdown.AddOptions(new List<string> { "Fixed target", "Moving target", "Reaction target" });
            _exerciseDropdown.onValueChanged.AddListener(_ => FilterTrainingConfigurations());
            _presetDropdown = Choice(card, "Published preset", new Vector2(0, 155), new Vector2(850, 44));
            _presetDropdown.onValueChanged.AddListener(_ => ApplySelectedPreset());

            _customToggle = new GameObject("Custom parameters", typeof(RectTransform), typeof(Toggle)).GetComponent<Toggle>();
            _customToggle.transform.SetParent(card, false);
            var toggleRect = _customToggle.GetComponent<RectTransform>(); toggleRect.sizeDelta = new Vector2(32, 32); toggleRect.anchoredPosition = new Vector2(-405, 105);
            var box = _customToggle.gameObject.AddComponent<Image>(); box.color = new Color(.25f, .3f, .38f);
            var check = CreateRect("Check", toggleRect, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(20, 20), Vector2.zero);
            var checkImage = check.gameObject.AddComponent<Image>(); checkImage.color = AccentColor;
            _customToggle.targetGraphic = box; _customToggle.graphic = checkImage;
            _customLabel = Label(card, "Customize (local-only ranking)", -205, 105, 350, 25, 15);
            _customToggle.onValueChanged.AddListener(_ => ApplySelectedPreset());

            Label(card, "Shared settings", -360, 70, 420, 24, 14);
            _endConditionDropdown = Choice(card, "End condition", new Vector2(-300, 10), new Vector2(250, 40));
            _endConditionDropdown.AddOptions(new List<string> { "Countdown", "Target count" });
            _endConditionDropdown.onValueChanged.AddListener(_ => UpdateEndValueHint());
            _endValueInput = Field(card, "Seconds / hits", 0, 10, 120, "60");
            _diameterInput = Field(card, "Target diameter m", 300, 10, 120, "1");
            _distanceInput = Field(card, "Distance m", -300, -55, 120, "10");
            _widthInput = Field(card, "Area width m", 0, -55, 120, "4");
            _heightInput = Field(card, "Area height m", 300, -55, 120, "3");
            _offsetXInput = Field(card, "Area offset X m", -300, -120, 120, "0");
            _offsetYInput = Field(card, "Area offset Y m", 0, -120, 120, "0");
            _preparationInput = Field(card, "Preparation s", 300, -120, 120, "3");

            _modeSpecificLabel = Label(card, "Mode-specific settings", -360, -155, 420, 24, 14);
            _movingSpeedInput = Field(card, "Target speed m/s", -300, -210, 120, "1.5", out _movingSpeedLabel);
            _trajectoryDropdown = Choice(card, "Trajectory", new Vector2(0, -210), new Vector2(250, 40));
            _trajectoryDropdown.AddOptions(new List<string> { "Random polyline", "Fixed polyline", "Random Bezier" });
            _sampleIntervalInput = Field(card, "Sample interval ms", 300, -210, 120, "50", out _sampleIntervalLabel);
            _hiddenWaitInput = Field(card, "Hidden wait ms", -300, -210, 120, "0", out _hiddenWaitLabel);

            _setupHint = Label(card, "Choose a preset, or enable Customize to edit shared and mode-specific settings.", 0, -270, 910, 34, 14);
            _startButton = CreateButton(card, "Start training", new Vector2(-180, -340), new Vector2(300, 42), AccentColor, StartSelectedTraining);
            ApplySelectedPreset();
        }
        private void BuildTrainingWorkflow(Transform parent)
        {
            CreateButton(_homeGroup.transform, "History", new Vector2(-310, -270), new Vector2(260, 44), AccentColor, OpenHistory);
            CreateButton(_homeGroup.transform, "Leaderboards", new Vector2(0, -270), new Vector2(300, 44), AccentColor, OpenLeaderboards);
            CreateButton(_homeGroup.transform, "Account", new Vector2(310, -270), new Vector2(260, 44), AccentColor, OpenProfile);
            _trainingGroup = FullPanel(parent, "Training HUD", false);
            _hud = Label(_trainingGroup.transform, "Preparing...", 0, 380, 1400, 52, 21);
            Label(_trainingGroup.transform, "+", 0, 0, 36, 36, 27);
            _pauseGroup = FullPanel(parent, "Pause Overlay", true);
            _pauseMessage = Label(_pauseGroup.transform, "Paused. This run is invalid for rankings.", 0, 120, 900, 100, 24);
            CreateButton(_pauseGroup.transform, "Resume training", new Vector2(0, 0), new Vector2(360, 54), AccentColor, ResumeTraining);
            CreateButton(_pauseGroup.transform, "End and view result", new Vector2(0, -80), new Vector2(360, 54), AccentColor, EndEarly);
            _resultGroup = FullPanel(parent, "Result Page", true);
            Label(_resultGroup.transform, "TRAINING RESULT", 0, 370, 1000, 50, 30);
            _resultText = Label(_resultGroup.transform, "", 0, 50, 1250, 540, 20);
            _eyeCareResultBanner = Label(_resultGroup.transform, "", 0, 310, 1100, 36, 16);
            _resultText.alignment = TextAnchor.UpperLeft;
            CreateButton(_resultGroup.transform, "Train again", new Vector2(-450, -330), new Vector2(260, 50), AccentColor, () => NavigateTo(AppPage.TrainingSetup));
            _retryResultButton = CreateButton(_resultGroup.transform, "Retry upload", new Vector2(-150, -330), new Vector2(260, 50), AccentColor, () => UploadRecord(_lastRecord, RenderResult));
            CreateButton(_resultGroup.transform, "View history", new Vector2(150, -330), new Vector2(260, 50), AccentColor, OpenHistory);
            CreateButton(_resultGroup.transform, "Home", new Vector2(450, -330), new Vector2(260, 50), AccentColor, () => NavigateTo(AppPage.Home));
            _historyGroup = FullPanel(parent, "History Page", true);
            Label(_historyGroup.transform, "PERSONAL HISTORY — LOCAL + SERVER", 0, 380, 1300, 48, 28);
            _fromInput = Field(_historyGroup.transform, "From (inclusive)", -430, 310, 220, "");
            _toInput = Field(_historyGroup.transform, "To (exclusive)", -100, 310, 220, "");
            _fromInput.placeholder.GetComponent<Text>().text = "yyyy-MM-dd"; _toInput.placeholder.GetComponent<Text>().text = "yyyy-MM-dd";
            CreateButton(_historyGroup.transform, "Apply dates", new Vector2(235, 310), new Vector2(210, 44), AccentColor, () => LoadHistory(false));
            CreateButton(_historyGroup.transform, "Home", new Vector2(520, 310), new Vector2(210, 44), AccentColor, () => NavigateTo(AppPage.Home));
            _historyStatus = Label(_historyGroup.transform, "", 0, 245, 1370, 44, 16);
            _historyRows = ScrollRows(_historyGroup.transform, "History rows", new Vector2(0, -15), new Vector2(1380, 470));
            CreateButton(_historyGroup.transform, "Reload / first page", new Vector2(-340, -340), new Vector2(300, 44), AccentColor, () => LoadHistory(false));
            _historyNext = CreateButton(_historyGroup.transform, "Next page", new Vector2(0, -340), new Vector2(260, 44), AccentColor, () => LoadHistory(true));
            CreateButton(_historyGroup.transform, "Upload pending", new Vector2(340, -340), new Vector2(300, 44), AccentColor, UploadAllPending);
            _boardGroup = FullPanel(parent, "Leaderboard Page", true);
            Label(_boardGroup.transform, "LEADERBOARDS — SEPARATE METRICS, NO COMPOSITE SCORE", 0, 380, 1400, 50, 26);
            _boardConfigDropdown = Choice(_boardGroup.transform, "Leaderboard preset", new Vector2(-330, 300), new Vector2(650, 44));
            _metricDropdown = Choice(_boardGroup.transform, "Metric", new Vector2(310, 300), new Vector2(500, 44));
            _boardScopeDropdown = Choice(_boardGroup.transform, "Scope", new Vector2(-410, 235), new Vector2(470, 44));
            _boardScopeDropdown.AddOptions(new List<string> { "Global — valid online standard runs", "Local — valid runs on this device" });
            CreateButton(_boardGroup.transform, "Show rankings", new Vector2(90, 235), new Vector2(260, 44), AccentColor, () => LoadLeaderboard(false));
            CreateButton(_boardGroup.transform, "Home", new Vector2(465, 235), new Vector2(210, 44), AccentColor, () => NavigateTo(AppPage.Home));
            _boardStatus = Label(_boardGroup.transform, "", 0, 175, 1370, 42, 16);
            _boardRows = ScrollRows(_boardGroup.transform, "Leaderboard rows", new Vector2(0, -65), new Vector2(1380, 420));
            _boardNext = CreateButton(_boardGroup.transform, "Next page", new Vector2(0, -340), new Vector2(260, 44), AccentColor, () => LoadLeaderboard(true));
            _boardConfigDropdown.onValueChanged.AddListener(_ => { PopulateMetrics(); ClearBoard(); });
            _metricDropdown.onValueChanged.AddListener(_ => ClearBoard()); _boardScopeDropdown.onValueChanged.AddListener(_ => { RebuildBoardConfigurations(); ClearBoard(); });
            _profileGroup = FullPanel(parent, "Account Page", true);
            _eyeCareGroup = FullPanel(parent, "Eye Care Rest Page", true);
            Label(_eyeCareGroup.transform, "EYE-CARE REST", 0, 250, 1000, 65, 32);
            _eyeCareStatus = Label(_eyeCareGroup.transform, "Rest is required before the next training session.", 0, 120, 1100, 100, 21);
            _eyeCareCountdown = Label(_eyeCareGroup.transform, "05:00 remaining", 0, 10, 600, 90, 42);
            _viewEyeCareResultButton = CreateButton(_eyeCareGroup.transform, "View / confirm session result", new Vector2(0, -95), new Vector2(420, 50), new Color(.18f, .23f, .29f), ViewEyeCareResult);
            _viewEyeCareResultButton.gameObject.SetActive(false);
            CreateButton(_eyeCareGroup.transform, "Continue after rest", new Vector2(0, -160), new Vector2(380, 56), AccentColor, ConfirmEyeCareRest);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _eyeCareShortenRestButton = CreateButton(_eyeCareGroup.transform, "开发者：缩短计时至 0:01", new Vector2(0, -235), new Vector2(420, 44), new Color(.48f, .35f, .18f), ShortenDeveloperEyeCareRest);
#endif
            Label(_profileGroup.transform, "ACCOUNT", 0, 285, 800, 60, 30);
            _profileStatus = Label(_profileGroup.transform, "", 0, 160, 1000, 100, 18);
            _nicknameInput = Field(_profileGroup.transform, "Public nickname", 0, 35, 500, "");
            _nicknameInput.characterLimit = 64;
            CreateButton(_profileGroup.transform, "Save nickname", new Vector2(0, -70), new Vector2(360, 50), AccentColor, SaveNickname);
            CreateButton(_profileGroup.transform, "Sign out on this client", new Vector2(0, -160), new Vector2(360, 50), AccentColor, SignOut);
            CreateButton(_profileGroup.transform, "Home", new Vector2(0, -250), new Vector2(360, 50), AccentColor, () => ShowProfile(false));
        }
        private CanvasGroup FullPanel(Transform parent, string name, bool background)
        {
            var rect = CreateRect(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (background) SetImage(rect.gameObject, name == "Pause Overlay" ? new Color(.02f, .03f, .04f, .94f) : BackgroundColor);
            var group = rect.gameObject.AddComponent<CanvasGroup>(); SetGroupVisible(group, false); return group;
        }
        private static Text Label(Transform parent, string text, float x, float y, float w, float h, int size)
        { return CreateText(parent, text, size, FontStyle.Normal, Color.white, new Vector2(x, y), new Vector2(w, h), TextAnchor.MiddleCenter); }
        private static InputField Field(Transform parent, string label, float x, float y, float width, string initial)
        {
            Text unusedLabel;
            return Field(parent, label, x, y, width, initial, out unusedLabel);
        }
        private static InputField Field(Transform parent, string label, float x, float y, float width, string initial, out Text labelText)
        {
            labelText = Label(parent, label, x, y + 28, width + 100, 25, 14);
            var input = CreateInputField(parent, new Vector2(x, y - 5), new Vector2(width, 36));
            input.gameObject.name = label + " Input"; input.text = initial; input.placeholder.GetComponent<Text>().text = ""; return input;
        }
        private static Dropdown Choice(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = CreateRect(name, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), size, position);
            var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(.16f, .22f, .29f);
            var dropdown = rect.gameObject.AddComponent<Dropdown>(); dropdown.targetGraphic = image;
            var caption = Label(rect, "Select...", -12, 0, size.x - 50, size.y, 16); caption.alignment = TextAnchor.MiddleLeft;
            dropdown.captionText = caption; Label(rect, "v", size.x / 2 - 20, 0, 25, 30, 17);
            var template = CreateRect("Template", rect, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 240), Vector2.zero); template.pivot = new Vector2(.5f, 1);
            template.gameObject.AddComponent<Image>().color = new Color(.08f, .12f, .18f);
            var scroll = template.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false;
            var viewport = CreateRect("Viewport", template, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>(); viewport.gameObject.AddComponent<Image>().color = new Color(.08f, .12f, .18f);
            var content = CreateRect("Content", viewport, new Vector2(0, 1), Vector2.one, new Vector2(0, 40), Vector2.zero); content.pivot = new Vector2(.5f, 1);
            var item = CreateRect("Item", content, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(0, 40), Vector2.zero);
            var toggle = item.gameObject.AddComponent<Toggle>(); var itemImage = item.gameObject.AddComponent<Image>(); itemImage.color = new Color(.12f, .2f, .28f);
            toggle.targetGraphic = itemImage;
            var tick = Label(item, "*", -size.x / 2 + 15, 0, 22, 30, 17); toggle.graphic = tick;
            var itemText = Label(item, "Option", 8, 0, size.x - 60, 36, 16); itemText.alignment = TextAnchor.MiddleLeft;
            dropdown.itemText = itemText; scroll.viewport = viewport; scroll.content = content; dropdown.template = template;
            template.gameObject.SetActive(false); return dropdown;
        }
        private static RectTransform ScrollRows(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var panel = CreateRect(name, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), size, position);
            panel.gameObject.AddComponent<Image>().color = new Color(.07f, .09f, .12f);
            var scroll = panel.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false;
            var viewport = CreateRect("Viewport", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>(); viewport.gameObject.AddComponent<Image>().color = new Color(.07f, .09f, .12f);
            var content = CreateRect("Content", viewport, new Vector2(0, 1), Vector2.one, Vector2.zero, Vector2.zero); content.pivot = new Vector2(.5f, 1);
            scroll.viewport = viewport; scroll.content = content; scroll.movementType = ScrollRect.MovementType.Clamped;
            return content;
        }
        private static void ClearRows(RectTransform content)
        {
            for (var i = content.childCount - 1; i >= 0; i--) { content.GetChild(i).gameObject.SetActive(false); Destroy(content.GetChild(i).gameObject); }
            content.sizeDelta = Vector2.zero; content.anchoredPosition = Vector2.zero;
        }
        private static void Row(RectTransform content, int index, string text, UnityEngine.Events.UnityAction action = null)
        {
            var rect = CreateRect("Row " + index, content, new Vector2(0, 1), new Vector2(1, 1), new Vector2(-24, 78), new Vector2(0, -index * 84 - 43));
            SetImage(rect.gameObject, index % 2 == 0 ? new Color(.12f, .16f, .21f) : new Color(.09f, .12f, .16f));
            var label = Label(rect, text, action == null ? 0 : -80, 0, action == null ? 1300 : 1100, 74, 16); label.alignment = TextAnchor.MiddleLeft;
            if (action != null) CreateButton(rect, "Details", new Vector2(570, 0), new Vector2(160, 46), AccentColor, action);
            content.sizeDelta = new Vector2(0, (index + 1) * 84 + 8);
        }
        private static float ParseFloat(string value)
        {
            float number; if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) throw new ArgumentException("Enter a number using '.' as the decimal separator.");
            return number;
        }
        private void InstallConfigurations(TrainingConfigurationResponse[] configurations)
        {
            _allConfigurations.Clear();
            if (configurations != null) _allConfigurations.AddRange(configurations);
            FilterTrainingConfigurations();
            RebuildBoardConfigurations();
            PopulateMetrics();
        }
        private void FilterTrainingConfigurations()
        {
            _fixedConfigurations.Clear();
            var exercise = ExerciseTypes[Mathf.Clamp(_exerciseDropdown.value, 0, ExerciseTypes.Length - 1)];
            _fixedConfigurations.AddRange(_allConfigurations.FindAll(c => c.ExerciseType == exercise));
            var labels = new List<string>();
            foreach (var config in _fixedConfigurations)
                labels.Add(config.Version + " — " + config.EndConditionValue + (config.EndConditionType == "Countdown" ? " seconds" : " hits"));
            if (labels.Count == 0) labels.Add("No " + exercise + " presets published");
            _presetDropdown.ClearOptions(); _presetDropdown.AddOptions(labels); _presetDropdown.SetValueWithoutNotify(0);
            ApplySelectedPreset();
        }
        private void ApplySelectedPreset()
        {
            if (_endValueInput == null || _exerciseDropdown == null) return;
            var exercise = ExerciseTypes[Mathf.Clamp(_exerciseDropdown.value, 0, ExerciseTypes.Length - 1)];
            var enabled = _customToggle.isOn;
            _endConditionDropdown.interactable = enabled;
            _customLabel.text = enabled ? "Customize (valid local-only scores)" : "Customize";
            var commonInputs = new[] { _endValueInput, _diameterInput, _distanceInput, _widthInput, _heightInput, _offsetXInput, _offsetYInput, _preparationInput };
            foreach (var input in commonInputs) input.interactable = enabled;
            var moving = exercise == "MovingTarget";
            var reaction = exercise == "ReactionTarget";
            _modeSpecificLabel.gameObject.SetActive(moving || reaction);
            foreach (var input in new[] { _movingSpeedInput, _sampleIntervalInput }) { input.gameObject.SetActive(moving); input.interactable = enabled; }
            _movingSpeedLabel.gameObject.SetActive(moving); _sampleIntervalLabel.gameObject.SetActive(moving);
            _trajectoryDropdown.gameObject.SetActive(moving); _trajectoryDropdown.interactable = enabled;
            _hiddenWaitInput.gameObject.SetActive(reaction); _hiddenWaitInput.interactable = enabled;
            _hiddenWaitLabel.gameObject.SetActive(reaction);
            _startButton.interactable = _fixedConfigurations.Count > 0 && !_creating;
            if (_fixedConfigurations.Count == 0)
            {
                _setupHint.text = "No presets are published for " + exercise + " yet.";
                return;
            }
            try
            {
                var c = _fixedConfigurations[Mathf.Clamp(_presetDropdown.value, 0, _fixedConfigurations.Count - 1)];
                _endConditionDropdown.SetValueWithoutNotify(c.EndConditionType == "Countdown" ? 0 : 1);
                _endValueInput.text = c.EndConditionValue.ToString(CultureInfo.InvariantCulture);
                if (exercise == "FixedTarget")
                {
                    var p = Training.FixedTargetParameters.Parse(c.Snapshot);
                    _diameterInput.text = F(p.TargetDiameterMeters); _distanceInput.text = F(p.DistanceMeters);
                    _widthInput.text = F(p.AreaWidthMeters); _heightInput.text = F(p.AreaHeightMeters);
                    _offsetXInput.text = F(p.CenterXMeters); _offsetYInput.text = F(p.CenterYMeters); _preparationInput.text = p.PreparationSeconds.ToString(CultureInfo.InvariantCulture);
                }
                else if (moving)
                {
                    var p = EsportsTraining.Client.Training.MovingTarget.MovingTargetParameters.Parse(c.Snapshot);
                    _diameterInput.text = F(p.TargetRadiusMeters * 2); _distanceInput.text = F(p.DistanceMeters);
                    _widthInput.text = F(p.AreaWidthMeters); _heightInput.text = F(p.AreaHeightMeters);
                    _offsetXInput.text = F(p.CenterXMeters); _offsetYInput.text = F(p.CenterYMeters); _preparationInput.text = p.PreparationSeconds.ToString(CultureInfo.InvariantCulture);
                    _movingSpeedInput.text = F(p.SpeedMetersPerSecond); _sampleIntervalInput.text = p.SampleIntervalMilliseconds.ToString(CultureInfo.InvariantCulture);
                    _trajectoryDropdown.SetValueWithoutNotify(p.TrajectoryType == "FixedPolyline" ? 1 : p.TrajectoryType == "RandomBezier" ? 2 : 0);
                }
                else
                {
                    var p = EsportsTraining.Client.Training.ReactionTargetParameters.Parse(c.Snapshot);
                    _diameterInput.text = F(p.TargetRadiusMeters * 2); _distanceInput.text = F(p.DistanceMeters);
                    _widthInput.text = F(p.AreaWidthMeters); _heightInput.text = F(p.AreaHeightMeters);
                    _offsetXInput.text = F(p.CenterXMeters); _offsetYInput.text = F(p.CenterYMeters); _preparationInput.text = p.PreparationSeconds.ToString(CultureInfo.InvariantCulture);
                    _hiddenWaitInput.text = p.HiddenWaitMilliseconds.ToString(CultureInfo.InvariantCulture);
                }
                var specific = moving ? "Moving target: speed, trajectory, coverage sampling" : reaction ? "Reaction target: hidden wait" : "Fixed target: nine-position grid";
                _setupHint.text = specific + " | " + (enabled ? "Custom settings are local-only." : "Preset may qualify for global rankings.");
            }
            catch (Exception e) { _setupHint.text = e.Message; _startButton.interactable = false; }
        }
        private void UpdateEndValueHint()
        {
            if (_endValueInput == null || !_customToggle.isOn) return;
            var countdown = _endConditionDropdown.value == 0;
            _endValueInput.text = countdown ? Mathf.Clamp(ParseIntOrDefault(_endValueInput.text, 60), 30, 300).ToString(CultureInfo.InvariantCulture)
                : Mathf.Clamp(ParseIntOrDefault(_endValueInput.text, 30), 20, 1000).ToString(CultureInfo.InvariantCulture);
        }
        private static int ParseIntOrDefault(string text, int fallback)
        { int value; return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback; }
        private static string F(float value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }
        private void NavigateTo(AppPage page)
        {
            if (!IsAuthenticated()) return;
            if (page == AppPage.TrainingSetup && (_eyeCareRestRequired || (_eyeCareState != null && _eyeCareState.IsRestRequired(_clock.UtcNow))))
            { ShowEyeCareRest(); return; }
            if (page == AppPage.TrainingSetup && _eyeCareSyncRequired)
            { _configurationList.text = "Synchronize eye-care status with the server before starting training."; return; }
            if (_creating) { _configurationList.text = "Please wait for the current request."; return; }
            if (page == _flow.CurrentPage) return;
            if (!_flow.TryNavigate(page)) return;
            _viewEpoch++;
            ShowProfile(false, false);
            if (_pageEnterMotion.IsActive()) _pageEnterMotion.Cancel(); if (_pageExitMotion.IsActive()) _pageExitMotion.Cancel(); CancelAllControlMotions();
            foreach (var group in new[] { _homeGroup, _configGroup, _settingsGroup, _trainingGroup, _resultGroup, _historyGroup, _boardGroup, _eyeCareGroup }) SetGroupVisible(group, false);
            var target = page == AppPage.Home ? _homeGroup : page == AppPage.TrainingSetup ? _configGroup : page == AppPage.Training ? _trainingGroup : page == AppPage.Result ? _resultGroup : page == AppPage.History ? _historyGroup : page == AppPage.Leaderboard ? _boardGroup : _settingsGroup;
            SetGroupVisible(target, true);
            AnimateControls(target, true);
            var sharedBackground = _canvas.transform.Find("Shared Interface Background");
            if (sharedBackground != null)
            {
                sharedBackground.SetAsFirstSibling();
                sharedBackground.gameObject.SetActive(page != AppPage.Training);
            }
            if (page == AppPage.TrainingSetup) ApplySelectedPreset();
        }
    }
}
