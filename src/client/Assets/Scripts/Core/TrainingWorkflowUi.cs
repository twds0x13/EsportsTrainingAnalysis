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
        private RectTransform _trainingCrosshair;
        private CanvasGroup _trainingGroup, _pauseGroup, _resultGroup, _historyGroup, _boardGroup, _profileGroup, _eyeCareGroup;
        private Text _eyeCareStatus, _eyeCareCountdown, _eyeCareAvailabilityNote, _eyeCareResultBanner;
        private Button _viewEyeCareResultButton;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Button _eyeCareRestPreviewButton, _eyeCareShortenRestButton;
#endif
        private Dropdown _eyeCareIntervalDropdown;
        private bool _eyeCareRestRequired;
        private bool _eyeCareSyncRequired, _eyeCareResultVisibleDuringRest, _developerEyeCareRestPreview, _eyeCareConfirmingRest;
        private string _eyeCareRestActionError;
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

        private CanvasGroup FullPanel(Transform parent, string name, bool background)
        {
            var rect = CreateRect(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            if (background) SetImage(rect.gameObject, name == "Pause Overlay" ? new Color(.02f, .03f, .04f, .94f) : BackgroundColor);
            var group = rect.gameObject.AddComponent<CanvasGroup>(); SetGroupVisible(group, false); return group;
        }
        private static Text Label(Transform parent, string text, float x, float y, float w, float h, int size)
        { return CreateText(parent, text, size, FontStyle.Normal, TextColor, new Vector2(x, y), new Vector2(w, h), TextAnchor.MiddleCenter); }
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
            var image = rect.gameObject.AddComponent<RoundedImage>(); image.color = PanelColor;
            var dropdown = rect.gameObject.AddComponent<Dropdown>(); dropdown.targetGraphic = image;
            var caption = Label(rect, "请选择……", -12, 0, size.x - 50, size.y, 16); caption.alignment = TextAnchor.MiddleLeft;
            dropdown.captionText = caption; Label(rect, "v", size.x / 2 - 20, 0, 25, 30, 17);
            var template = CreateRect("Template", rect, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 240), Vector2.zero); template.pivot = new Vector2(.5f, 1);
            template.gameObject.AddComponent<RoundedImage>().color = BackgroundColor;
            var scroll = template.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false;
            var viewport = CreateRect("Viewport", template, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>(); viewport.gameObject.AddComponent<RoundedImage>().color = BackgroundColor;
            var content = CreateRect("Content", viewport, new Vector2(0, 1), Vector2.one, new Vector2(0, 40), Vector2.zero); content.pivot = new Vector2(.5f, 1);
            var item = CreateRect("Item", content, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(0, 40), Vector2.zero);
            var toggle = item.gameObject.AddComponent<Toggle>(); var itemImage = item.gameObject.AddComponent<RoundedImage>(); itemImage.color = StageColor;
            toggle.targetGraphic = itemImage;
            var tick = Label(item, "*", -size.x / 2 + 15, 0, 22, 30, 17); toggle.graphic = tick;
            var itemText = Label(item, "选项", 8, 0, size.x - 60, 36, 16); itemText.alignment = TextAnchor.MiddleLeft;
            dropdown.itemText = itemText; scroll.viewport = viewport; scroll.content = content; dropdown.template = template;
            template.gameObject.SetActive(false); return dropdown;
        }
        private static RectTransform ScrollRows(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var panel = CreateRect(name, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), size, position);
            var panelImage = panel.gameObject.AddComponent<RoundedImage>(); panelImage.color = PanelColor; panelImage.CornerRadius = 8f;
            var scroll = panel.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false;
            var viewport = CreateRect("Viewport", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>(); var viewportImage = viewport.gameObject.AddComponent<RoundedImage>(); viewportImage.color = PanelColor; viewportImage.CornerRadius = 6f;
            viewport.offsetMin = new Vector2(8, 8); viewport.offsetMax = new Vector2(-24, -8);
            var content = CreateRect("Content", viewport, new Vector2(0, 1), Vector2.one, Vector2.zero, Vector2.zero); content.pivot = new Vector2(.5f, 1);
            scroll.viewport = viewport; scroll.content = content; scroll.movementType = ScrollRect.MovementType.Clamped;
            var track = CreateRect("Vertical scrollbar", panel, new Vector2(1, 0), Vector2.one, new Vector2(8, -16), new Vector2(-8, 0));
            SetImage(track.gameObject, BackgroundColor);
            var handle = CreateRect("Handle", track, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>(); scrollbar.handleRect = handle;
            scrollbar.targetGraphic = SetImage(handle.gameObject, MutedColor); scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar; scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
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
            var rowImage = rect.gameObject.AddComponent<RoundedImage>(); rowImage.color = index % 2 == 0 ? PanelColor : BackgroundColor; rowImage.CornerRadius = 6f;
            var label = Label(rect, text, action == null ? 0 : -80, 0, action == null ? 1300 : 1100, 74, 16); label.alignment = TextAnchor.MiddleLeft;
            if (action != null) CreateButton(rect, "详情", new Vector2(570, 0), new Vector2(160, 46), AccentColor, action);
            content.sizeDelta = new Vector2(0, (index + 1) * 84 + 8);
        }
        private static float ParseFloat(string value)
        {
            float number; if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) throw new ArgumentException("请输入数字，并使用小数点“.”作为小数分隔符。");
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
                labels.Add(config.Version + " — " + config.EndConditionValue + (config.EndConditionType == "Countdown" ? " 秒" : " 次命中"));
            if (labels.Count == 0) labels.Add("暂无" + DisplayExerciseType(exercise) + "已发布预设");
            _presetDropdown.ClearOptions(); _presetDropdown.AddOptions(labels); _presetDropdown.SetValueWithoutNotify(0);
            ApplySelectedPreset();
        }
        private void ApplySelectedPreset()
        {
            if (_endValueInput == null || _exerciseDropdown == null) return;
            var exercise = ExerciseTypes[Mathf.Clamp(_exerciseDropdown.value, 0, ExerciseTypes.Length - 1)];
            var enabled = _customToggle.isOn;
            _endConditionDropdown.interactable = enabled;
            _customLabel.text = enabled ? "自定义参数（仅参与本地排名，可上传历史）" : "自定义参数";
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
            RefreshSetupPresentation();
            _startButton.interactable = _fixedConfigurations.Count > 0 && !_creating;
            if (_fixedConfigurations.Count == 0)
            {
                _setupHint.text = "尚未发布该项目的预设：" + exercise + "。";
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
                var specific = moving ? "移动靶：速度、轨迹、覆盖率采样" : reaction ? "反应靶：隐藏等待时间" : "固定靶：九宫格";
                _setupHint.text = specific + " | " + (enabled ? "自定义参数：仅参与本地排名，可上传个人历史。" : "标准预设：符合条件的有效成绩参与全局排名。");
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
        private static string DisplayTrajectoryType(string value)
        {
            switch (value) { case "RandomPolyline": return "随机折线"; case "FixedPolyline": return "固定折线"; case "RandomBezier": return "随机贝塞尔曲线"; default: return value; }
        }
        private static string DisplayExerciseType(string value)
        {
            switch (value) { case "FixedTarget": return "固定靶"; case "MovingTarget": return "移动靶"; case "ReactionTarget": return "反应靶"; default: return value; }
        }
        private static string DisplayResultValidity(string value)
        {
            switch (value) { case "Valid": return "有效"; case "Invalid": return "无效"; default: return value; }
        }
        private static string DisplayRankingScope(string value)
        {
            switch (value) { case "GlobalEligible": return "可参与全球排名"; case "LocalOnly": return "仅本地"; case "unranked": return "不计入排名"; default: return value; }
        }
        private static string DisplayEndConditionType(string value)
        {
            switch (value) { case "Countdown": return "倒计时"; case "TargetCount": return "目标数量"; default: return value; }
        }
        private static string DisplaySyncStatus(string value)
        {
            switch (value) { case "NotQueued": return "未排队"; case "Pending": return "待上传"; case "Uploaded": return "已上传"; case "Failed": return "失败"; default: return value; }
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
            { _configurationList.text = "开始训练前，请先与服务器同步护眼状态。"; return; }
            if (_creating) { _configurationList.text = "请等待当前请求完成。"; return; }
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
            if (page == AppPage.TrainingSetup) RefreshSetupPresentation();
        }
    }
}
