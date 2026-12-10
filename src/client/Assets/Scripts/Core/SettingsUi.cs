using System;
using System.Collections.Generic;
using EsportsTraining.Client.Persistence;
using UnityEngine;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication
    {
        private Dropdown _fullscreenDropdown, _resolutionDropdown, _frameRateDropdown;
        private Slider _sensitivitySlider;
        private Text _sensitivityValue;
        private float _sensitivityDraft;
        private readonly List<ResolutionChoice> _resolutionChoices = new List<ResolutionChoice>();

        private struct ResolutionChoice
        {
            public int Width;
            public int Height;
            public string Label;
        }

        private void BuildSettingsEntries(RectTransform card)
        {
            _fullscreenDropdown = AddSelectionSetting(card, "全屏模式", 250f);
            _resolutionDropdown = AddSelectionSetting(card, "分辨率", 160f);
            _frameRateDropdown = AddSelectionSetting(card, "帧率", 70f);
            _sensitivitySlider = AddSliderSetting(card, "鼠标灵敏度", -20f, .01f, 1f, .01f, value => { _sensitivityDraft = value; UpdateSensitivityLabel(value); });
            AddKeyBindingSetting(card, "退出 / 暂停按键", -110f);
            AddApiUrlSetting(card, -200f);
            var eyeCareRow = CreateSettingRow(card, "护眼休息间隔", -290f);
            _eyeCareIntervalDropdown = Choice(eyeCareRow, "护眼间隔", new Vector2(180f, 0f), new Vector2(620f, 46f));
            _eyeCareIntervalDropdown.AddOptions(new List<string> { "15 分钟", "20 分钟", "25 分钟", "30 分钟", "35 分钟", "40 分钟", "45 分钟", "50 分钟", "55 分钟", "60 分钟" });
            _eyeCareIntervalDropdown.SetValueWithoutNotify(3);
            BuildFullscreenOptions();
            BuildResolutionOptions();
            BuildFrameRateOptions();
        }

        private RectTransform CreateSettingRow(Transform parent, string label, float y)
        {
            var row = CreateRect(label + " Setting", parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(1200f, 74f), new Vector2(0f, y));
            var rowImage = row.gameObject.AddComponent<RoundedImage>(); rowImage.color = PanelColor; rowImage.CornerRadius = 10f;
            // Keep the label inside the row with a deliberate left inset.
            CreateText(row, label, 18, FontStyle.Normal, TextColor, new Vector2(-375f, 0f), new Vector2(390f, 44f), TextAnchor.MiddleLeft);
            return row;
        }

        private Dropdown AddSelectionSetting(Transform parent, string label, float y)
        {
            var row = CreateSettingRow(parent, label, y);
            var dropdown = Choice(row, label + " Selection", new Vector2(180f, 0f), new Vector2(620f, 46f));
            dropdown.gameObject.name = label + " Selection";
            return dropdown;
        }

        private Toggle AddTickboxSetting(Transform parent, string label, float y, bool initial, Action<bool> changed)
        {
            var row = CreateSettingRow(parent, label, y);
            var rect = CreateRect(label + " Tickbox", row, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(36f, 36f), new Vector2(370f, 0f));
            var image = rect.gameObject.AddComponent<RoundedImage>(); image.color = StageColor; image.CornerRadius = 6f;
            var toggle = rect.gameObject.AddComponent<Toggle>(); toggle.targetGraphic = image;
            var mark = CreateText(rect, "✓", 22, FontStyle.Bold, AccentColor, Vector2.zero, new Vector2(32f, 32f), TextAnchor.MiddleCenter);
            toggle.graphic = mark; toggle.isOn = initial;
            toggle.onValueChanged.AddListener(value => changed?.Invoke(value));
            return toggle;
        }

        private Slider AddSliderSetting(Transform parent, string label, float y, float min, float max, float initial, Action<float> changed)
        {
            var row = CreateSettingRow(parent, label, y);
            var rect = CreateRect(label + " Slider", row, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(440f, 12f), new Vector2(140f, 0f));
            var background = rect.gameObject.AddComponent<RoundedImage>(); background.color = StageColor; background.CornerRadius = 14f;
            var slider = rect.gameObject.AddComponent<Slider>(); slider.targetGraphic = background; slider.minValue = min; slider.maxValue = max; slider.value = initial;
            var fill = CreateRect("Fill", rect, new Vector2(0f, .2f), new Vector2(.5f, .8f), Vector2.zero, Vector2.zero);
            var fillImage = fill.gameObject.AddComponent<RoundedImage>(); fillImage.color = AccentColor; fillImage.CornerRadius = 14f; slider.fillRect = fill;
            var handle = CreateRect("Handle", rect, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(28f, 28f), Vector2.zero);
            var handleImage = handle.gameObject.AddComponent<RoundedImage>(); handleImage.color = Color.white; handleImage.CornerRadius = 14f; slider.handleRect = handle;
            slider.onValueChanged.AddListener(value => changed?.Invoke(value));
            slider.gameObject.name = label + " Slider";
            _sensitivityValue = CreateText(row, "", 16, FontStyle.Normal, TextColor, new Vector2(500f, 8f), new Vector2(100f, 38f), TextAnchor.MiddleRight);
            CreateText(row, "低", 16, FontStyle.Normal, MutedColor, new Vector2(-40f, -24f), new Vector2(80f, 25f), TextAnchor.MiddleLeft);
            CreateText(row, "高", 16, FontStyle.Normal, MutedColor, new Vector2(320f, -24f), new Vector2(80f, 25f), TextAnchor.MiddleRight);
            UpdateSensitivityLabel(initial);
            return slider;
        }

        private Button AddKeyBindingSetting(Transform parent, string label, float y)
        {
            var row = CreateSettingRow(parent, label, y);
            var button = CreateButton(row, "", new Vector2(180f, 0f), new Vector2(620f, 46f), AccentColor, () => _capturingKey = true);
            button.gameObject.name = label + " Key Binding";
            _exitKeyText = CreateText(button.transform, "", 16, FontStyle.Bold, Color.white, Vector2.zero, new Vector2(410f, 34f), TextAnchor.MiddleCenter);
            return button;
        }

        private void AddApiUrlSetting(Transform parent, float y)
        {
            var row = CreateSettingRow(parent, "API 基础地址", y);
            _apiUrlInput = CreateInputField(row, new Vector2(180f, 0f), new Vector2(620f, 46f));
            _apiUrlInput.gameObject.name = "API URL Input";
        }

        private void BuildFullscreenOptions()
        {
            _fullscreenDropdown.ClearOptions();
            _fullscreenDropdown.AddOptions(new List<string> { "无边框全屏", "窗口模式" });
        }

        private void BuildResolutionOptions()
        {
            _resolutionChoices.Clear();
            _resolutionChoices.Add(new ResolutionChoice { Width = 0, Height = 0, Label = "当前显示器（原生分辨率）" });
            var seen = new HashSet<string>();
            foreach (var resolution in Screen.resolutions)
            {
                var key = resolution.width + "x" + resolution.height;
                if (!seen.Add(key)) continue;
                _resolutionChoices.Add(new ResolutionChoice
                {
                    Width = resolution.width,
                    Height = resolution.height,
                    Label = resolution.width + " × " + resolution.height
                });
            }
            _resolutionDropdown.ClearOptions();
            var labels = new List<string>(); foreach (var choice in _resolutionChoices) labels.Add(choice.Label);
            _resolutionDropdown.AddOptions(labels);
        }

        private void BuildFrameRateOptions()
        {
            _frameRateDropdown.ClearOptions();
            _frameRateDropdown.AddOptions(new List<string> { "不限制", "30 FPS", "60 FPS", "120 FPS", "144 FPS", "240 FPS" });
        }

        private void SelectSettingsValues()
        {
            _fullscreenDropdown.SetValueWithoutNotify(_settings.FullscreenMode == "Windowed" ? 1 : 0);
            _resolutionDropdown.SetValueWithoutNotify(FindResolutionIndex(_settings.ResolutionWidth, _settings.ResolutionHeight));
            _frameRateDropdown.SetValueWithoutNotify(FrameRateIndex(_settings.FrameRate));
            _sensitivitySlider.SetValueWithoutNotify(_settings.MouseSensitivity);
            _sensitivityDraft = _settings.MouseSensitivity;
            UpdateSensitivityLabel(_settings.MouseSensitivity);
            _exitKeyText.text = "请按下要绑定的按键（当前：" + _settings.ExitKey + ")";
        }


        private void UpdateSensitivityLabel(float value)
        {
            if (_sensitivityValue != null) _sensitivityValue.text = value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private int FindResolutionIndex(int width, int height)
        {
            if (width <= 0 || height <= 0) return 0;
            for (var i = 0; i < _resolutionChoices.Count; i++)
                if (_resolutionChoices[i].Width == width && _resolutionChoices[i].Height == height) return i;
            return 0;
        }

        private int FrameRateIndex(int value)
        {
            switch (value) { case 30: return 1; case 60: return 2; case 120: return 3; case 144: return 4; case 240: return 5; default: return 0; }
        }

        private string FullscreenModeValue() { return _fullscreenDropdown.value == 1 ? "Windowed" : "Borderless"; }
        private ResolutionChoice SelectedResolution() { return _resolutionChoices[Mathf.Clamp(_resolutionDropdown.value, 0, _resolutionChoices.Count - 1)]; }
        private int SelectedResolutionWidth() { return SelectedResolution().Width; }
        private int SelectedResolutionHeight() { return SelectedResolution().Height; }
        private int SelectedFrameRate()
        {
            switch (_frameRateDropdown.value) { case 1: return 30; case 2: return 60; case 3: return 120; case 4: return 144; case 5: return 240; default: return -1; }
        }

        private Rect GetLetterboxViewport()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return new Rect(0f, 0f, 1f, 1f);
            var targetWidth = _settings != null && _settings.ResolutionWidth > 0 ? _settings.ResolutionWidth : Screen.width;
            var targetHeight = _settings != null && _settings.ResolutionHeight > 0 ? _settings.ResolutionHeight : Screen.height;
            var targetAspect = targetWidth / (float)Mathf.Max(1, targetHeight);
            var currentAspect = Screen.width / (float)Screen.height;
            if (currentAspect > targetAspect)
            {
                var width = targetAspect / currentAspect;
                return new Rect((1f - width) * .5f, 0f, width, 1f);
            }
            if (currentAspect < targetAspect)
            {
                var height = currentAspect / targetAspect;
                return new Rect(0f, (1f - height) * .5f, 1f, height);
            }
            return new Rect(0f, 0f, 1f, 1f);
        }

        private static void SetBar(RectTransform rect, float minX, float minY, float maxX, float maxY)
        {
            rect.anchorMin = new Vector2(minX, minY); rect.anchorMax = new Vector2(maxX, maxY); rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        }

        private void ApplyDisplaySettings()
        {
            if (_settings == null) return;
            var mode = _settings.FullscreenMode == "Windowed" ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            if (_settings.ResolutionWidth > 0 && _settings.ResolutionHeight > 0)
                Screen.SetResolution(_settings.ResolutionWidth, _settings.ResolutionHeight, mode);
            else
                Screen.fullScreenMode = mode;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = _settings.FrameRate;
        }

    }
}
