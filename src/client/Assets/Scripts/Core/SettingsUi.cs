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
        private float _sensitivityDraft;
        private readonly List<ResolutionChoice> _resolutionChoices = new List<ResolutionChoice>();
        private Image _letterboxTop, _letterboxBottom, _letterboxLeft, _letterboxRight;

        private struct ResolutionChoice
        {
            public int Width;
            public int Height;
            public string Label;
        }

        private void BuildSettingsEntries(RectTransform card)
        {
            _fullscreenDropdown = AddSelectionSetting(card, "Fullscreen mode", 205f);
            _resolutionDropdown = AddSelectionSetting(card, "Resolution", 130f);
            _frameRateDropdown = AddSelectionSetting(card, "Frame rate", 55f);
            _sensitivitySlider = AddSliderSetting(card, "Mouse sensitivity", -20f, .01f, 1f, .01f, value => _sensitivityDraft = value);
            AddKeyBindingSetting(card, "Exit / pause key", -95f);
            AddApiUrlSetting(card, -170f);
            var eyeCareRow = CreateSettingRow(card, "Eye-care break interval", -245f);
            _eyeCareIntervalDropdown = Choice(eyeCareRow, "Eye-care interval", new Vector2(220f, 0f), new Vector2(430f, 42f));
            _eyeCareIntervalDropdown.AddOptions(new List<string> { "15 minutes", "20 minutes", "25 minutes", "30 minutes", "35 minutes", "40 minutes", "45 minutes", "50 minutes", "55 minutes", "60 minutes" });
            _eyeCareIntervalDropdown.SetValueWithoutNotify(3);
            BuildFullscreenOptions();
            BuildResolutionOptions();
            BuildFrameRateOptions();
        }

        private RectTransform CreateSettingRow(Transform parent, string label, float y)
        {
            var row = CreateRect(label + " Setting", parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(880f, 60f), new Vector2(0f, y));
            SetImage(row.gameObject, new Color(.08f, .11f, .15f, 1f));
            CreateText(row, label, 16, FontStyle.Bold, Color.white, new Vector2(-255f, 0f), new Vector2(300f, 42f), TextAnchor.MiddleLeft);
            return row;
        }

        private Dropdown AddSelectionSetting(Transform parent, string label, float y)
        {
            var row = CreateSettingRow(parent, label, y);
            var dropdown = Choice(row, label + " Selection", new Vector2(220f, 0f), new Vector2(430f, 42f));
            dropdown.gameObject.name = label + " Selection";
            return dropdown;
        }

        private Toggle AddTickboxSetting(Transform parent, string label, float y, bool initial, Action<bool> changed)
        {
            var row = CreateSettingRow(parent, label, y);
            var rect = CreateRect(label + " Tickbox", row, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(36f, 36f), new Vector2(370f, 0f));
            var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(.18f, .24f, .31f);
            var toggle = rect.gameObject.AddComponent<Toggle>(); toggle.targetGraphic = image;
            var mark = CreateText(rect, "✓", 22, FontStyle.Bold, AccentColor, Vector2.zero, new Vector2(32f, 32f), TextAnchor.MiddleCenter);
            toggle.graphic = mark; toggle.isOn = initial;
            toggle.onValueChanged.AddListener(value => changed?.Invoke(value));
            return toggle;
        }

        private Slider AddSliderSetting(Transform parent, string label, float y, float min, float max, float initial, Action<float> changed)
        {
            var row = CreateSettingRow(parent, label, y);
            var rect = CreateRect(label + " Slider", row, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(430f, 28f), new Vector2(220f, 0f));
            var background = rect.gameObject.AddComponent<Image>(); background.color = new Color(.16f, .22f, .29f);
            var slider = rect.gameObject.AddComponent<Slider>(); slider.targetGraphic = background; slider.minValue = min; slider.maxValue = max; slider.value = initial;
            var fill = CreateRect("Fill", rect, new Vector2(0f, .2f), new Vector2(.5f, .8f), Vector2.zero, Vector2.zero);
            fill.gameObject.AddComponent<Image>().color = AccentColor; slider.fillRect = fill;
            var handle = CreateRect("Handle", rect, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(24f, 36f), Vector2.zero);
            handle.gameObject.AddComponent<Image>().color = Color.white; slider.handleRect = handle;
            slider.onValueChanged.AddListener(value => changed?.Invoke(value));
            slider.gameObject.name = label + " Slider";
            return slider;
        }

        private Button AddKeyBindingSetting(Transform parent, string label, float y)
        {
            var row = CreateSettingRow(parent, label, y);
            var button = CreateButton(row, "", new Vector2(220f, 0f), new Vector2(430f, 42f), AccentColor, () => _capturingKey = true);
            button.gameObject.name = label + " Key Binding";
            _exitKeyText = CreateText(button.transform, "", 16, FontStyle.Bold, Color.white, Vector2.zero, new Vector2(410f, 34f), TextAnchor.MiddleCenter);
            return button;
        }

        private void AddApiUrlSetting(Transform parent, float y)
        {
            var row = CreateSettingRow(parent, "API base URL", y);
            _apiUrlInput = CreateInputField(row, new Vector2(220f, 0f), new Vector2(430f, 42f));
            _apiUrlInput.gameObject.name = "API URL Input";
        }

        private void BuildFullscreenOptions()
        {
            _fullscreenDropdown.ClearOptions();
            _fullscreenDropdown.AddOptions(new List<string> { "Borderless fullscreen", "Windowed" });
        }

        private void BuildResolutionOptions()
        {
            _resolutionChoices.Clear();
            _resolutionChoices.Add(new ResolutionChoice { Width = 0, Height = 0, Label = "Current display (native)" });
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
            _frameRateDropdown.AddOptions(new List<string> { "Unlimited", "30 FPS", "60 FPS", "120 FPS", "144 FPS", "240 FPS" });
        }

        private void SelectSettingsValues()
        {
            _fullscreenDropdown.SetValueWithoutNotify(_settings.FullscreenMode == "Windowed" ? 1 : 0);
            _resolutionDropdown.SetValueWithoutNotify(FindResolutionIndex(_settings.ResolutionWidth, _settings.ResolutionHeight));
            _frameRateDropdown.SetValueWithoutNotify(FrameRateIndex(_settings.FrameRate));
            _sensitivitySlider.SetValueWithoutNotify(_settings.MouseSensitivity);
            _sensitivityDraft = _settings.MouseSensitivity;
            _exitKeyText.text = "Press a key to bind (current: " + _settings.ExitKey + ")";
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

        private void BuildLetterboxBars(Transform parent)
        {
            _letterboxTop = CreateLetterboxBar("Letterbox Top", parent);
            _letterboxBottom = CreateLetterboxBar("Letterbox Bottom", parent);
            _letterboxLeft = CreateLetterboxBar("Letterbox Left", parent);
            _letterboxRight = CreateLetterboxBar("Letterbox Right", parent);
            _letterboxTop.transform.SetAsLastSibling(); _letterboxBottom.transform.SetAsLastSibling();
            _letterboxLeft.transform.SetAsLastSibling(); _letterboxRight.transform.SetAsLastSibling();
        }

        private static Image CreateLetterboxBar(string name, Transform parent)
        {
            var rect = CreateRect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var image = rect.gameObject.AddComponent<Image>(); image.color = Color.black; image.raycastTarget = false;
            return image;
        }

        private void UpdateLetterboxBars()
        {
            if (_letterboxTop == null || Screen.width <= 0 || Screen.height <= 0) return;
            var targetWidth = _settings != null && _settings.ResolutionWidth > 0 ? _settings.ResolutionWidth : Screen.width;
            var targetHeight = _settings != null && _settings.ResolutionHeight > 0 ? _settings.ResolutionHeight : Screen.height;
            var viewport = GetLetterboxViewport();
            var left = viewport.xMin; var right = 1f - viewport.xMax;
            var bottom = viewport.yMin; var top = 1f - viewport.yMax;
            SetBar(_letterboxTop.rectTransform, 0f, 1f - top, 1f, 1f);
            SetBar(_letterboxBottom.rectTransform, 0f, 0f, 1f, bottom);
            SetBar(_letterboxLeft.rectTransform, 0f, bottom, left, 1f - top);
            SetBar(_letterboxRight.rectTransform, 1f - right, bottom, 1f, 1f - top);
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
            UpdateLetterboxBars();
        }

    }
}
