using System;
using System.Collections.Generic;
using System.Globalization;
using EsportsTraining.Client.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    // Runtime views share the existing workflow; no training or persistence rules live here.
    public sealed partial class StartupApplication
    {
        private static readonly Color TextColor = new Color32(237, 242, 246, 255);
        private static readonly Color LineColor = new Color32(64, 81, 94, 255);
        private static readonly Color StageColor = new Color32(37, 59, 73, 255);
        private static readonly Color WarningColor = new Color32(223, 188, 131, 255);
        private static readonly Color SuccessColor = new Color32(170, 207, 192, 255);
        private Text _homeModeTitle, _homeModeDescription, _advancedToggleText, _configurationVersion;
        private Text _resultValidity, _resultScope, _resultUpload, _resultContext, _hudStatistics, _hudShortcut;
        private readonly Text[] _resultMetricLabels = new Text[3], _resultMetricValues = new Text[3];
        private readonly Button[] _homeModes = new Button[3];
        private RectTransform _advancedPanel, _movingParameterRow, _trajectoryParameterRow, _reactionParameterRow;
        private RectTransform _resultDetailsPanel, _resultDetailsContent;
        private Button _againButton, _continueRestButton;
        private TargetPreviewGraphic _homePreview;
        private bool _advancedExpanded;

        private static Text LeftText(Transform parent, string text, float x, float y, float width, float height, int size = 18, Color? color = null)
        {
            return CreateText(parent, text, size, FontStyle.Normal, color ?? TextColor, new Vector2(x, y), new Vector2(width, height), TextAnchor.MiddleLeft);
        }

        private static void Rule(Transform parent, float y, float width = 1392)
        {
            var line = CreateRect("Divider", parent, Vector2.one * .5f, Vector2.one * .5f, new Vector2(width, 1), new Vector2(0, y));
            SetImage(line.gameObject, LineColor).raycastTarget = false;
        }

        private void BuildPageHeader(Transform page, string active, bool navigation = true)
        {
            var logo = CreateRect("Product mark", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(34, 34), new Vector2(-675, 397));
            var logoImage = SetImage(logo.gameObject, AccentColor); logoImage.raycastTarget = false;
            LeftText(page, "电竞训练分析", -529, 397, 240, 48, 24);
            if (navigation)
            {
                HeaderButton(page, "训练", -280, active == "训练", () => NavigateShell(AppPage.Home));
                HeaderButton(page, "训练记录", -100, active == "训练记录", () => NavigateShell(AppPage.History));
                HeaderButton(page, "排行榜", 80, active == "排行榜", () => NavigateShell(AppPage.Leaderboard));
                HeaderButton(page, "设置", 475, active == "设置", () => NavigateShell(AppPage.Settings));
                HeaderButton(page, "账号", 630, active == "账号", () => { if (!_eyeCareRestRequired) OpenProfile(); });
            }
            Rule(page, 352);
        }

        private void HeaderButton(Transform parent, string label, float x, bool active, UnityEngine.Events.UnityAction action)
        {
            var button = CreateButton(parent, label, new Vector2(x, 397), new Vector2(150, 46), BackgroundColor, action);
            button.GetComponentInChildren<Text>().color = active ? TextColor : MutedColor;
            if (active)
            {
                var line = CreateRect("Current page", button.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(-36, 2), new Vector2(0, -2));
                SetImage(line.gameObject, AccentColor).raycastTarget = false;
            }
        }

        private void NavigateShell(AppPage destination)
        {
            if (!IsAuthenticated()) return;
            if (_eyeCareRestRequired) { ShowEyeCareRest(); return; }
            ShowProfile(false);
            if (_flow.CurrentPage != AppPage.Home) NavigateTo(AppPage.Home);
            if (_flow.CurrentPage != AppPage.Home) return;
            if (destination == AppPage.History) OpenHistory();
            else if (destination == AppPage.Leaderboard) OpenLeaderboards();
            else if (destination == AppPage.Settings) OpenSettings();
        }

        private CanvasGroup BuildLoginPage(Transform parent)
        {
            var group = FullPanel(parent, "Login Page", true);
            BuildPageHeader(group.transform, "", false);
            LeftText(group.transform, "练习定位、追踪\n与反应。", -355, 110, 650, 190, 48);
            LeftText(group.transform, "固定靶、移动靶、反应靶\n记录每一次训练的原始表现。", -350, -45, 650, 90, 21, MutedColor);
            var preview = CreateRect("Login target pattern", group.transform, Vector2.one * .5f, Vector2.one * .5f, new Vector2(160, 160), new Vector2(-595, -225));
            preview.gameObject.AddComponent<TargetPreviewGraphic>().color = AccentColor;
            LeftText(group.transform, "登录并开始训练", 375, 150, 500, 65, 32);
            _loginStatus = LeftText(group.transform, "将在浏览器中完成登录，成功后返回客户端。", 375, 65, 500, 90, 18, MutedColor);
            _signInButton = CreateButton(group.transform, "登录", new Vector2(375, -40), new Vector2(500, 60), AccentColor, SignInWithKeycloak);
            _registerButton = CreateButton(group.transform, "创建账号", new Vector2(375, -120), new Vector2(500, 56), PanelColor, RegisterWithKeycloak);
            CreateButton(group.transform, "退出客户端", new Vector2(225, -210), new Vector2(200, 45), BackgroundColor, ExitApplication);
            return group;
        }

        private CanvasGroup BuildHomePage(Transform parent)
        {
            var group = FullPanel(parent, "Home Page", true); var page = group.transform;
            BuildPageHeader(page, "训练");
            LeftText(page, "开始训练", -440, 292, 500, 65, 34);
            var range = CreateRect("Training preview", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(720, 360), new Vector2(-335, 55));
            var rangeImage = range.gameObject.AddComponent<RoundedImage>(); rangeImage.color = StageColor; rangeImage.CornerRadius = 10f; rangeImage.raycastTarget = false;
            var diagram = CreateRect("Target diagram", range, Vector2.one * .5f, Vector2.one * .5f, new Vector2(285, 285), new Vector2(0, 15));
            _homePreview = diagram.gameObject.AddComponent<TargetPreviewGraphic>(); _homePreview.color = AccentColor;
            LeftText(range, "训练场景示意", -180, -148, 300, 30, 16, MutedColor);
            _homeModeTitle = LeftText(page, "固定靶", 420, 185, 480, 70, 42);
            _homeModeDescription = LeftText(page, "", 420, 75, 480, 100, 21, MutedColor);
            _configurationSummary = LeftText(page, "正在加载训练预设……", 420, -20, 480, 65, 17, MutedColor);
            CreateButton(page, "选择预设并配置", new Vector2(420, -95), new Vector2(480, 58), AccentColor, OpenConfigurations);
            var descriptions = new[] { "定位与切换", "持续追踪", "反应与启动" };
            for (var i = 0; i < 3; i++)
            {
                var mode = i;
                _homeModes[i] = CreateButton(page, DisplayExerciseType(ExerciseTypes[i]) + "\n" + descriptions[i], new Vector2((i - 1) * 470, -220), new Vector2(450, 95), PanelColor, () => SelectHomeMode(mode));
            }
            Rule(page, -300);
            _serviceStatus = LeftText(page, "正在检查服务状态……", -245, -345, 900, 65, 16, MutedColor);
            CreateButton(page, "刷新连接", new Vector2(370, -345), new Vector2(180, 44), PanelColor, RefreshServiceAndConfigurations);
            CreateButton(page, "退出客户端", new Vector2(580, -345), new Vector2(180, 44), BackgroundColor, ExitApplication);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _eyeCareRestPreviewButton = EdgeDeveloperButton(page, "发起护眼", StartDeveloperEyeCareRestPreview);
#endif
            SelectHomeMode(0);
            return group;
        }

        private void SelectHomeMode(int index)
        {
            index = Mathf.Clamp(index, 0, 2);
            _homeModeTitle.text = DisplayExerciseType(ExerciseTypes[index]);
            _homeModeDescription.text = new[] { "在九宫格间切换目标，\n练习定位与连续点击。", "让准星跟随移动目标，\n练习持续追踪。", "等待目标出现，\n再完成定位与点击。" }[index];
            _homePreview.Mode = index; _homePreview.SetVerticesDirty();
            for (var i = 0; i < _homeModes.Length; i++)
                if (_homeModes[i] != null) _homeModes[i].GetComponent<Image>().color = i == index ? StageColor : PanelColor;
            if (_exerciseDropdown != null && _exerciseDropdown.value != index) _exerciseDropdown.value = index;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Button EdgeDeveloperButton(Transform page, string label, UnityEngine.Events.UnityAction action)
        {
            var holder = CreateRect("Developer actions", page, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(80, 80), new Vector2(-44, 0));
            var button = CreateButton(holder, label, Vector2.zero, new Vector2(80, 80), PanelColor, action);
            button.GetComponentInChildren<Text>().fontSize = 15; button.GetComponentInChildren<Text>().color = WarningColor;
            return button;
        }
#endif

        private CanvasGroup BuildConfigurationPage(Transform parent)
        {
            var group = FullPanel(parent, "Configuration Page", true); var page = group.transform;
            BuildPageHeader(page, "训练");
            LeftText(page, "训练配置", -435, 296, 520, 58, 32);
            CreateButton(page, "返回", new Vector2(575, 296), new Vector2(190, 46), PanelColor, GoHome);
            _configurationList = LeftText(page, "正在加载配置……", -225, 245, 940, 38, 16, MutedColor);
            BuildTrainingSetupControls(page);
            return group;
        }

        private RectTransform ParameterRow(string name)
        {
            var rect = CreateRect(name, _advancedPanel.Find("Advanced parameter scroll/Viewport/Content"), new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 92), Vector2.zero);
            var layout = rect.gameObject.AddComponent<LayoutElement>(); layout.preferredHeight = 92; layout.minHeight = 92;
            return rect;
        }

        private void BuildTrainingSetupControls(Transform page)
        {
            _exerciseDropdown = Choice(page, "训练模式", new Vector2(-525, 178), new Vector2(320, 44));
            _exerciseDropdown.AddOptions(new List<string> { "固定靶", "移动靶", "反应靶" });
            _exerciseDropdown.onValueChanged.AddListener(_ => FilterTrainingConfigurations());
            _presetDropdown = Choice(page, "已发布预设", new Vector2(-50, 178), new Vector2(590, 44));
            _presetDropdown.onValueChanged.AddListener(_ => ApplySelectedPreset());
            var toggleRect = CreateRect("Custom parameters", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(28, 28), new Vector2(-672, 118));
            _customToggle = toggleRect.gameObject.AddComponent<Toggle>(); var image = SetImage(toggleRect.gameObject, LineColor);
            var check = CreateRect("Check", toggleRect, Vector2.one * .5f, Vector2.one * .5f, new Vector2(18, 18), Vector2.zero);
            _customToggle.targetGraphic = image; _customToggle.graphic = SetImage(check.gameObject, AccentColor);
            _customToggle.SetIsOnWithoutNotify(false);
            _customLabel = LeftText(page, "自定义参数", -390, 118, 510, 36, 17);
            _customToggle.onValueChanged.AddListener(_ => ApplySelectedPreset());
            _endConditionDropdown = Choice(page, "结束条件", new Vector2(-545, 30), new Vector2(280, 42));
            _endConditionDropdown.AddOptions(new List<string> { "倒计时", "目标数量" });
            _endConditionDropdown.onValueChanged.AddListener(_ => UpdateEndValueHint());
            LeftText(page, "结束条件", -545, 65, 280, 26, 16, MutedColor);
            _endValueInput = Field(page, "目标数量 / 时长（秒）", -225, 35, 240, "60");
            _preparationInput = Field(page, "准备时间（秒）", 65, 35, 240, "3");
            var advancedButton = CreateButton(page, "查看全部参数", new Vector2(-455, -45), new Vector2(460, 40), BackgroundColor, ToggleAdvancedParameters);
            _advancedToggleText = advancedButton.GetComponentInChildren<Text>(); _advancedToggleText.alignment = TextAnchor.MiddleLeft;
            _advancedPanel = CreateRect("Advanced parameters", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(940, 290), new Vector2(-225, -220));
            _configurationVersion = LeftText(_advancedPanel, "配置版本：尚未加载", 0, 125, 920, 35, 15, MutedColor);
            var content = ScrollRows(_advancedPanel, "Advanced parameter scroll", new Vector2(0, -15), new Vector2(940, 235));
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>(); layout.childControlHeight = true; layout.childForceExpandHeight = false; layout.childControlWidth = true; layout.childForceExpandWidth = true; layout.padding = new RectOffset(14, 14, 10, 10); layout.spacing = 8;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var row = ParameterRow("Target geometry");
            _diameterInput = Field(row, "目标直径（米）", -225, -5, 340, "1"); _distanceInput = Field(row, "距离（米）", 225, -5, 340, "10");
            row = ParameterRow("Training area");
            _widthInput = Field(row, "训练区域宽度（米）", -225, -5, 340, "4"); _heightInput = Field(row, "训练区域高度（米）", 225, -5, 340, "3");
            row = ParameterRow("Area offset");
            _offsetXInput = Field(row, "训练区域 X 轴偏移（米）", -225, -5, 340, "0"); _offsetYInput = Field(row, "训练区域 Y 轴偏移（米）", 225, -5, 340, "0");
            _movingParameterRow = ParameterRow("Moving target parameters");
            _movingSpeedInput = Field(_movingParameterRow, "目标速度（米/秒）", -225, -5, 340, "1.5", out _movingSpeedLabel);
            _sampleIntervalInput = Field(_movingParameterRow, "采样间隔（毫秒）", 225, -5, 340, "50", out _sampleIntervalLabel);
            _trajectoryParameterRow = ParameterRow("Trajectory parameters");
            _modeSpecificLabel = LeftText(_trajectoryParameterRow, "移动轨迹", -225, 23, 340, 30, 16, MutedColor);
            _trajectoryDropdown = Choice(_trajectoryParameterRow, "轨迹", new Vector2(-225, -15), new Vector2(340, 40));
            _trajectoryDropdown.AddOptions(new List<string> { "随机折线", "固定折线", "随机贝塞尔曲线" });
            _reactionParameterRow = ParameterRow("Reaction target parameters");
            _hiddenWaitInput = Field(_reactionParameterRow, "隐藏等待时间（毫秒）", -225, -5, 340, "0", out _hiddenWaitLabel);
            _advancedPanel.gameObject.SetActive(false);
            var sidebar = CreateRect("Setup summary", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(335, 540), new Vector2(510, -70));
            var sidebarImage = sidebar.gameObject.AddComponent<RoundedImage>(); sidebarImage.color = PanelColor; sidebarImage.CornerRadius = 12f; sidebarImage.raycastTarget = false;
            LeftText(sidebar, "本次训练", 0, 215, 285, 50, 25);
            _setupHint = LeftText(sidebar, "选择标准预设，或启用自定义参数。", 0, 40, 285, 260, 19, MutedColor);
            _startButton = CreateButton(sidebar, "开始训练", new Vector2(0, -170), new Vector2(285, 54), AccentColor, StartSelectedTraining);
            CreateButton(sidebar, "刷新预设", new Vector2(0, -235), new Vector2(285, 42), BackgroundColor, RefreshConfigurations);
        }

        private void ToggleAdvancedParameters()
        {
            _advancedExpanded = !_advancedExpanded; _advancedPanel.gameObject.SetActive(_advancedExpanded);
            _advancedToggleText.text = _advancedExpanded ? "收起详细参数" : "查看全部参数";
            if (_advancedExpanded) LayoutRebuilder.ForceRebuildLayoutImmediate(_advancedPanel);
        }

        private void RefreshSetupPresentation()
        {
            var index = Mathf.Clamp(_exerciseDropdown.value, 0, 2);
            _movingParameterRow.gameObject.SetActive(index == 1); _trajectoryParameterRow.gameObject.SetActive(index == 1); _reactionParameterRow.gameObject.SetActive(index == 2);
            _configurationVersion.text = "配置版本：" + (_fixedConfigurations.Count == 0 ? "尚未加载" : _fixedConfigurations[Mathf.Clamp(_presetDropdown.value, 0, _fixedConfigurations.Count - 1)].Version);
            _homePreview.Mode = index; _homePreview.SetVerticesDirty();
            _homeModeTitle.text = DisplayExerciseType(ExerciseTypes[index]);
            _homeModeDescription.text = new[] { "在九宫格间切换目标，\n练习定位与连续点击。", "让准星跟随移动目标，\n练习持续追踪。", "等待目标出现，\n再完成定位与点击。" }[index];
            for (var i = 0; i < 3; i++) _homeModes[i].GetComponent<Image>().color = i == index ? StageColor : PanelColor;
        }

        private void BuildTrainingWorkflow(Transform parent)
        {
            _trainingGroup = FullPanel(parent, "Training HUD", false);
            _hud = Label(_trainingGroup.transform, "准备中……", 0, 355, 600, 60, 28);
            _hudStatistics = Label(_trainingGroup.transform, "", -370, 395, 650, 40, 18);
            _hudShortcut = Label(_trainingGroup.transform, "", 470, 395, 480, 40, 16); _hudShortcut.color = MutedColor;
            _trainingCrosshair = BuildTrainingCrosshair(_trainingGroup.transform);
            _pauseGroup = FullPanel(parent, "Pause Overlay", true);
            Label(_pauseGroup.transform, "训练已暂停", 0, 155, 900, 65, 34);
            _pauseMessage = Label(_pauseGroup.transform, "本次成绩不参与排名。", 0, 70, 900, 75, 21);
            CreateButton(_pauseGroup.transform, "继续训练", new Vector2(0, -35), new Vector2(370, 56), AccentColor, ResumeTraining);
            CreateButton(_pauseGroup.transform, "结束并查看结果", new Vector2(0, -115), new Vector2(370, 54), PanelColor, EndEarly);
            BuildResultPage(parent); BuildHistoryPage(parent); BuildLeaderboardPage(parent); BuildAccountPage(parent); BuildRestPage(parent);
        }

        private RectTransform BuildTrainingCrosshair(Transform parent)
        {
            var root = CreateRect("Training Crosshair", parent, Vector2.one * .5f, Vector2.one * .5f,
                new Vector2(24f, 24f), Vector2.zero);
            AddCrosshairSegment(root, new Vector2(0f, 7f), new Vector2(2f, 8f));
            AddCrosshairSegment(root, new Vector2(0f, -7f), new Vector2(2f, 8f));
            AddCrosshairSegment(root, new Vector2(-7f, 0f), new Vector2(8f, 2f));
            AddCrosshairSegment(root, new Vector2(7f, 0f), new Vector2(8f, 2f));
            root.gameObject.SetActive(false);
            return root;
        }

        private static void AddCrosshairSegment(Transform parent, Vector2 position, Vector2 size)
        {
            var segment = CreateRect("Segment", parent, Vector2.one * .5f, Vector2.one * .5f, size, position);
            var image = SetImage(segment.gameObject, Color.white);
            image.raycastTarget = false;
            var shadow = segment.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .8f);
            shadow.effectDistance = new Vector2(1f, -1f);
            shadow.useGraphicAlpha = true;
        }

        private void BuildResultPage(Transform parent)
        {
            _resultGroup = FullPanel(parent, "Result Page", true); var page = _resultGroup.transform; BuildPageHeader(page, "训练");
            LeftText(page, "训练结果", -440, 295, 500, 60, 32);
            _resultContext = LeftText(page, "", -100, 244, 1180, 40, 17, MutedColor);
            _eyeCareResultBanner = LeftText(page, "", 0, 200, 1380, 40, 16, WarningColor);
            _resultValidity = LeftText(page, "", -545, 149, 300, 40, 18, SuccessColor);
            _resultScope = LeftText(page, "", -110, 149, 500, 40, 18, MutedColor);
            _resultUpload = LeftText(page, "", 500, 149, 320, 40, 18, MutedColor);
            Rule(page, 115);
            for (var i = 0; i < 3; i++)
            {
                _resultMetricLabels[i] = LeftText(page, "", -465 + i * 470, 65, 450, 38, 18, MutedColor);
                _resultMetricValues[i] = LeftText(page, "—", -465 + i * 470, -1, 450, 80, 38);
            }
            Rule(page, -65);
            CreateButton(page, "查看记录详情与参数", new Vector2(-465, -106), new Vector2(450, 42), BackgroundColor, () => _resultDetailsPanel.gameObject.SetActive(!_resultDetailsPanel.gameObject.activeSelf));
            _resultDetailsContent = ScrollRows(page, "Result details scroll", new Vector2(0, -245), new Vector2(1380, 220));
            _resultDetailsPanel = (RectTransform)_resultDetailsContent.parent.parent;
            _resultText = LeftText(_resultDetailsContent, "", 0, 0, 1320, 600, 18);
            var rect = _resultText.rectTransform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1); rect.pivot = new Vector2(.5f, 1); rect.anchoredPosition = new Vector2(0, -14); _resultText.alignment = TextAnchor.UpperLeft;
            _resultDetailsPanel.gameObject.SetActive(false);
            _againButton = CreateButton(page, "再次训练", new Vector2(-540, -395), new Vector2(290, 52), AccentColor, () => NavigateTo(AppPage.TrainingSetup));
            _retryResultButton = CreateButton(page, "重试上传", new Vector2(-220, -395), new Vector2(270, 52), PanelColor, () => UploadRecord(_lastRecord, RenderResult));
            CreateButton(page, "查看训练记录", new Vector2(120, -395), new Vector2(330, 52), PanelColor, OpenHistory);
            CreateButton(page, "返回主页", new Vector2(540, -395), new Vector2(290, 52), BackgroundColor, () => { if (_eyeCareRestRequired) ShowEyeCareRest(); else NavigateTo(AppPage.Home); });
        }

        private void RenderResultPresentation()
        {
            var r = _lastRecord; if (r?.Submission == null) return; var s = r.Submission;
            _resultContext.text = DisplayExerciseType(r.ExerciseType) + "    /    " + r.ConfigurationVersion + "    /    " + s.EndedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            var flags = Qualification(r).Split(new[] { " / " }, StringSplitOptions.None);
            _resultValidity.text = "成绩：" + flags[0]; _resultValidity.color = flags[0].Contains("无效") ? WarningColor : SuccessColor;
            _resultScope.text = "排名：" + (flags.Length > 1 ? string.Join(" / ", flags, 1, flags.Length - 1) : "不参与排名");
            _resultUpload.text = "同步：" + DisplaySyncStatus(r.SyncStatus);
            var total = s.ValidClickCount + s.InvalidClickCount;
            _resultMetricLabels[0].text = "命中率"; _resultMetricValues[0].text = (total == 0 ? 0 : s.ValidClickCount / (decimal)total).ToString("P2", CultureInfo.InvariantCulture);
            _resultMetricLabels[1].text = "有效训练时长"; _resultMetricValues[1].text = (s.ActiveDurationMs / 1000d).ToString("0.000", CultureInfo.InvariantCulture) + " 秒";
            var key = r.ExerciseType == "MovingTarget" ? "crosshairCoverageRate" : r.ExerciseType == "ReactionTarget" ? "averageReactionTimeMs" : "averageClickIntervalMs";
            _resultMetricLabels[2].text = r.ExerciseType == "MovingTarget" ? "准星覆盖率" : r.ExerciseType == "ReactionTarget" ? "平均反应时间" : "平均命中间隔";
            decimal value;
            _resultMetricValues[2].text = s.ExerciseMetrics != null && s.ExerciseMetrics.TryGetValue(key, out value) ? (key == "crosshairCoverageRate" ? value.ToString("P2", CultureInfo.InvariantCulture) : value.ToString("0.00", CultureInfo.InvariantCulture) + " 毫秒") : "—";
            _retryResultButton.gameObject.SetActive(r.SyncStatus != "Uploaded"); _againButton.interactable = !_eyeCareRestRequired;
            var height = Mathf.Max(220, _resultText.preferredHeight + 28); _resultText.rectTransform.sizeDelta = new Vector2(1320, height); _resultDetailsContent.sizeDelta = new Vector2(0, height + 28);
        }

        private void BuildHistoryPage(Transform parent)
        {
            _historyGroup = FullPanel(parent, "History Page", true); var page = _historyGroup.transform; BuildPageHeader(page, "训练记录");
            LeftText(page, "训练记录", -440, 296, 500, 58, 32);
            _fromInput = Field(page, "开始日期（包含）", -520, 208, 310, ""); _toInput = Field(page, "结束日期（不包含）", -150, 208, 310, "");
            _fromInput.placeholder.GetComponent<Text>().text = "yyyy-MM-dd"; _toInput.placeholder.GetComponent<Text>().text = "yyyy-MM-dd";
            CreateButton(page, "应用日期范围", new Vector2(235, 208), new Vector2(270, 44), PanelColor, () => LoadHistory(false));
            _historyStatus = LeftText(page, "", 0, 137, 1380, 55, 17, MutedColor);
            _historyRows = ScrollRows(page, "History rows", new Vector2(0, -100), new Vector2(1380, 420));
            CreateButton(page, "重新加载 / 首页", new Vector2(-480, -375), new Vector2(350, 48), PanelColor, () => LoadHistory(false));
            _historyNext = CreateButton(page, "下一页", new Vector2(0, -375), new Vector2(290, 48), PanelColor, () => LoadHistory(true));
            CreateButton(page, "上传待同步记录", new Vector2(480, -375), new Vector2(350, 48), PanelColor, UploadAllPending);
        }

        private void BuildLeaderboardPage(Transform parent)
        {
            _boardGroup = FullPanel(parent, "Leaderboard Page", true); var page = _boardGroup.transform; BuildPageHeader(page, "排行榜");
            LeftText(page, "排行榜", -440, 296, 500, 58, 32);
            LeftText(page, "每项指标独立排名", 360, 296, 600, 40, 18, MutedColor);
            _boardConfigDropdown = Choice(page, "排行榜预设", new Vector2(-365, 220), new Vector2(650, 44));
            _metricDropdown = Choice(page, "指标", new Vector2(320, 220), new Vector2(650, 44));
            _boardScopeDropdown = Choice(page, "范围", new Vector2(-365, 150), new Vector2(650, 44));
            _boardScopeDropdown.AddOptions(new List<string> { "全局：在线标准训练", "本地：此设备的有效训练" });
            CreateButton(page, "查看排名", new Vector2(320, 150), new Vector2(650, 44), PanelColor, () => LoadLeaderboard(false));
            _boardStatus = LeftText(page, "", 0, 92, 1380, 48, 17, MutedColor);
            _boardRows = ScrollRows(page, "Leaderboard rows", new Vector2(0, -145), new Vector2(1380, 400));
            _boardNext = CreateButton(page, "下一页", new Vector2(0, -390), new Vector2(290, 48), PanelColor, () => LoadLeaderboard(true));
            _boardConfigDropdown.onValueChanged.AddListener(_ => { PopulateMetrics(); ClearBoard(); });
            _metricDropdown.onValueChanged.AddListener(_ => ClearBoard()); _boardScopeDropdown.onValueChanged.AddListener(_ => { RebuildBoardConfigurations(); ClearBoard(); });
        }

        private void BuildAccountPage(Transform parent)
        {
            _profileGroup = FullPanel(parent, "Account Page", true); var page = _profileGroup.transform; BuildPageHeader(page, "账号");
            LeftText(page, "账号", -440, 296, 500, 58, 32);
            _profileStatus = LeftText(page, "", -210, 180, 960, 110, 19, MutedColor);
            _nicknameInput = Field(page, "公开昵称", -300, 45, 700, ""); _nicknameInput.characterLimit = 64;
            CreateButton(page, "保存昵称", new Vector2(-480, -55), new Vector2(340, 52), AccentColor, SaveNickname);
            CreateButton(page, "在此客户端退出登录", new Vector2(-435, -180), new Vector2(430, 50), PanelColor, SignOut);
            CreateButton(page, "返回", new Vector2(520, 296), new Vector2(240, 46), PanelColor, () => ShowProfile(false));
        }

        private void BuildRestPage(Transform parent)
        {
            _eyeCareGroup = FullPanel(parent, "Eye Care Rest Page", true); var page = _eyeCareGroup.transform;
            var restBackground = page.GetComponent<Image>(); restBackground.color = new Color32(37, 59, 55, 255); restBackground.raycastTarget = false;
            var restMark = CreateRect("Product mark", page, Vector2.one * .5f, Vector2.one * .5f, new Vector2(34, 34), new Vector2(-675, 397));
            SetImage(restMark.gameObject, MutedColor).raycastTarget = false;
            LeftText(page, "电竞训练分析", -529, 397, 240, 48, 24, MutedColor);
            Label(page, "让眼睛休息一下", 0, 210, 1100, 65, 36);
            _eyeCareStatus = Label(page, "把视线移开屏幕，看看远处。", 0, 125, 1080, 44, 20); _eyeCareStatus.color = MutedColor;
            _eyeCareCountdown = Label(page, "05:00", 0, 5, 850, 110, 64);
            var countdownCaption = Label(page, "休息剩余时间", 0, -76, 500, 34, 16); countdownCaption.color = MutedColor;
            _eyeCareAvailabilityNote = Label(page, "完成休息后，可以开始下一次训练。", 0, -125, 1100, 42, 18); _eyeCareAvailabilityNote.color = MutedColor;
            _viewEyeCareResultButton = CreateButton(page, "查看本次结果", new Vector2(-175, -190), new Vector2(300, 52), PanelColor, ViewEyeCareResult);
            _continueRestButton = CreateButton(page, "休息结束后继续", new Vector2(175, -190), new Vector2(300, 52), PanelColor, ConfirmEyeCareRest);
            _continueRestButton.interactable = false;
            LeftText(page, "关闭软件超过 5 分钟，同样计为有效休息。", 0, -280, 840, 55, 18, MutedColor).alignment = TextAnchor.MiddleCenter;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _eyeCareShortenRestButton = EdgeDeveloperButton(page, "计时 1 秒", ShortenDeveloperEyeCareRest);
#endif
        }
    }
}
