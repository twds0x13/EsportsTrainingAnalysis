using System;
using System.Collections;
using System.Linq;
using EsportsTraining.Client.EyeCare;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Persistence;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication
    {
        private IEnumerator SynchronizeEyeCare(long closedDurationMilliseconds, Action<bool> completed)
        {
            if (string.IsNullOrEmpty(_accountKey) || _eyeCareStore == null || _eyeCareState == null)
            { completed?.Invoke(false); yield break; }
            EyeCareResponse response = null;
            ApiError error = null;
            var pendingCloseDuration = closedDurationMilliseconds > 0
                ? closedDurationMilliseconds
                : _eyeCareState.PendingClosedDurationMilliseconds;
            if (pendingCloseDuration > 0)
            {
                _eyeCareSyncRequired = true;
                yield return _api.RecordApplicationResume(pendingCloseDuration, value => response = value, value => error = value);
                if (response != null)
                {
                    _eyeCareState.PendingClosedDurationMilliseconds = 0;
                    _eyeCareSyncRequired = false;
                }
            }
            if (error == null && response == null)
                yield return _api.GetEyeCare(value => response = value, value => error = value);
            if (error != null || response == null)
            {
                _eyeCareState.Validate();
                _eyeCareRestRequired = _eyeCareState.IsRestRequired(_clock.UtcNow);
                if (_eyeCareRestRequired) ShowEyeCareRest();
                completed?.Invoke(error == null);
                yield break;
            }

            if (!ApplyEyeCareResponse(response))
            {
                completed?.Invoke(false);
                yield break;
            }
            if (_eyeCareState.PendingClosedDurationMilliseconds == 0) _eyeCareSyncRequired = false;
            completed?.Invoke(true);
        }

        private bool ApplyEyeCareResponse(EyeCareResponse response, bool restAcknowledged = false)
        {
            if (restAcknowledged)
            {
                _eyeCareState.RestUntilUtc = null;
                _eyeCareState.RestPendingConfirmation = false;
            }
            var pending = _sessionStore.LoadAll(_accountKey, out _localWarning)
                .Where(record => record.ApiBaseUrl == _settings.ApiBaseUrl && record.Submission != null &&
                    record.SyncStatus != "Uploaded" && !_expiredUploads.Contains(record.SessionId))
                .ToArray();
            EyeCareRules.MergeServerState(_eyeCareState, response.IntervalMinutes,
                response.AccumulatedTrainingMilliseconds, response.RestUntilUtc, response.IsRestRequired,
                response.TrainingEligibleAfterUtc, response.ServerTimeUtc, _clock.UtcNow, pending.Length > 0);
            foreach (var record in pending)
                EyeCareRules.RecordSession(_eyeCareState, record.SessionId, record.Submission.ActiveDurationMs, record.Submission.EndedAtUtc);
            try { _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState); }
            catch (Exception exception)
            {
                _localWarning = "无法在本地保存护眼状态：" + exception.Message;
                return false;
            }
            UpdateEyeCareRestState();
            return true;
        }

        private void UpdateEyeCareRestState()
        {
            if (_eyeCareState == null) { _eyeCareRestRequired = false; return; }
            _eyeCareRestRequired = _eyeCareState.IsRestRequired(_clock.UtcNow);
            if (_eyeCareRestRequired) ShowEyeCareRest();
            else if (_eyeCareGroup != null && _eyeCareGroup.gameObject.activeSelf)
            {
                SetGroupVisible(_eyeCareGroup, false);
                ShowEyeCareReturnPage();
            }
        }

        private void ShowEyeCareRest()
        {
            if (_eyeCareGroup == null || _eyeCareState == null) return;
            _eyeCareRestRequired = _eyeCareState.IsRestRequired(_clock.UtcNow);
            if (!_eyeCareRestRequired) { UpdateEyeCareRestState(); return; }
            if (!_eyeCareGroup.gameObject.activeSelf) _eyeCareReturnPage = _flow.CurrentPage;
            _eyeCareResultVisibleDuringRest = false;
            _viewEyeCareResultButton.gameObject.SetActive(true);
            SetEyeCareResultButtonAvailability(_eyeCareReturnPage == AppPage.Result && !_developerEyeCareRestPreview);
            if (_flow != null && _flow.CurrentPage != AppPage.Training)
            {
                foreach (var group in new[] { _homeGroup, _configGroup, _settingsGroup, _resultGroup, _historyGroup, _boardGroup, _profileGroup })
                    if (group != null) SetGroupVisible(group, false);
                SetGroupVisible(_eyeCareGroup, true);
            }
            var remaining = _eyeCareState.RestUntilUtc.HasValue
                ? _eyeCareState.RestUntilUtc.Value - _clock.UtcNow
                : TimeSpan.Zero;
            _continueRestButton.interactable = IsRestTimeElapsed() && !_eyeCareConfirmingRest;
            if (_againButton != null) _againButton.interactable = false;
            _eyeCareCountdown.text = FormatEyeCareCountdown(remaining);
            _eyeCareStatus.text = "把视线移开屏幕，看看远处。";
            var availabilityNote = remaining > TimeSpan.Zero
                ? (_eyeCareReturnPage == AppPage.Result
                    ? "本次结果已保留。完成休息后，可以开始下一次训练。"
                    : "完成休息后，可以开始下一次训练。")
                : "休息时间已满。点击“休息结束后继续”确认后即可开始训练。";
            _eyeCareAvailabilityNote.text = string.IsNullOrEmpty(_eyeCareRestActionError)
                ? availabilityNote
                : _eyeCareRestActionError;
            if (_eyeCareResultBanner != null)
                _eyeCareResultBanner.text = "护眼休息：" + _eyeCareCountdown.text + " — 可以查看本次成绩；休息结束前无法开始其他训练。";
        }

        private void UpdateEyeCareWorkflow()
        {
            if (_eyeCareState == null) return;
            if (_eyeCareRestRequired)
            {
                var remaining = _eyeCareState.RestUntilUtc.HasValue
                    ? _eyeCareState.RestUntilUtc.Value - _clock.UtcNow
                    : TimeSpan.Zero;
                _eyeCareCountdown.text = FormatEyeCareCountdown(remaining);
                _continueRestButton.interactable = IsRestTimeElapsed() && !_eyeCareConfirmingRest;
                if (_againButton != null) _againButton.interactable = false;
                if (_eyeCareResultVisibleDuringRest && _flow.CurrentPage == AppPage.Result)
                {
                    if (_eyeCareResultBanner != null)
                        _eyeCareResultBanner.text = "护眼休息：" + _eyeCareCountdown.text + " — 可以查看本次成绩；确认后才能开始其他训练。";
                }
                else ShowEyeCareRest();
            }
        }

        private void SetEyeCareResultButtonAvailability(bool available)
        {
            if (_viewEyeCareResultButton == null) return;
            _viewEyeCareResultButton.interactable = available;
            var label = _viewEyeCareResultButton.GetComponentInChildren<Text>();
            if (label != null) label.color = available ? TextColor : MutedColor;
        }

        private void ViewEyeCareResult()
        {
            if (_eyeCareReturnPage != AppPage.Result) return;
            _eyeCareResultVisibleDuringRest = true;
            SetGroupVisible(_eyeCareGroup, false);
            SetGroupVisible(_resultGroup, true);
        }

        private void ShowEyeCareReturnPage()
        {
            switch (_eyeCareReturnPage)
            {
                case AppPage.TrainingSetup: SetGroupVisible(_configGroup, true); break;
                case AppPage.Result: SetGroupVisible(_resultGroup, true); break;
                case AppPage.Settings: SetGroupVisible(_settingsGroup, true); RefreshEyeCareSettingsView(); break;
                case AppPage.History: SetGroupVisible(_historyGroup, true); break;
                case AppPage.Leaderboard: SetGroupVisible(_boardGroup, true); break;
                default: SetGroupVisible(_homeGroup, true); break;
            }
        }

        private bool IsRestTimeElapsed() => _eyeCareState != null &&
            (!_eyeCareState.RestUntilUtc.HasValue || _eyeCareState.RestUntilUtc.Value <= _clock.UtcNow);

        private static string FormatEyeCareCountdown(TimeSpan remaining)
        {
            var seconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
            return string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }

        private void ConfirmEyeCareRest()
        {
            UpdateEyeCareWorkflow();
            if (!_eyeCareRestRequired || !IsRestTimeElapsed() || _eyeCareConfirmingRest) return;
            _eyeCareConfirmingRest = true;
            _eyeCareRestActionError = null;
            _continueRestButton.interactable = false;
            StartCoroutine(ConfirmEyeCareRestRoutine());
        }

        private IEnumerator ConfirmEyeCareRestRoutine()
        {
            while (_uploadBusy) yield return null;
            var pending = _sessionStore.LoadAll(_accountKey, out _localWarning)
                .Where(record => record.ApiBaseUrl == _settings.ApiBaseUrl && record.Submission != null &&
                    record.SyncStatus != "Uploaded" && !_expiredUploads.Contains(record.SessionId))
                .ToArray();
            foreach (var record in pending)
            {
                yield return UploadRecordCore(record, null);
                if (record.SyncStatus != "Uploaded" && !_expiredUploads.Contains(record.SessionId))
                {
                    _eyeCareConfirmingRest = false;
                    _continueRestButton.interactable = IsRestTimeElapsed();
                    _eyeCareRestActionError = "训练结果尚未同步，护眼状态仍受保护。请检查连接后重试上传。";
                    yield break;
                }
            }

            if (!_eyeCareRestRequired)
            {
                _eyeCareConfirmingRest = false;
                yield break;
            }
            if (!IsRestTimeElapsed())
            {
                _eyeCareConfirmingRest = false;
                _continueRestButton.interactable = false;
                _eyeCareRestActionError = "同步后服务端重新计算了休息截止时间，请等待倒计时结束。";
                yield break;
            }

            EyeCareResponse response = null;
            ApiError error = null;
            yield return _api.CompleteEyeCareRest(value => response = value, value => error = value);
            if (error != null || response == null)
            {
                _eyeCareConfirmingRest = false;
                _continueRestButton.interactable = IsRestTimeElapsed();
                _eyeCareRestActionError = "确认休息失败，请检查连接后重试。 " + (error == null ? string.Empty : Describe(error));
                yield break;
            }
            if (!ApplyEyeCareResponse(response, restAcknowledged: true))
            {
                _eyeCareConfirmingRest = false;
                _continueRestButton.interactable = true;
                _eyeCareRestActionError = "服务器已确认休息，但本地状态保存失败；请重试以同步状态。";
                yield break;
            }
            _eyeCareConfirmingRest = false;
            _developerEyeCareRestPreview = false;
            _eyeCareRestActionError = null;
            _eyeCareResultVisibleDuringRest = false;
            if (_eyeCareResultBanner != null) _eyeCareResultBanner.text = string.Empty;
        }

        private void SetEyeCareInterval(int intervalMinutes)
        {
            var index = (intervalMinutes - EyeCareRules.MinimumIntervalMinutes) / 5;
            _eyeCareIntervalDropdown.SetValueWithoutNotify(Mathf.Clamp(index, 0, 9));
        }

        private int SelectedEyeCareInterval() => EyeCareRules.MinimumIntervalMinutes + 5 * _eyeCareIntervalDropdown.value;

        private IEnumerator SaveSettingsWithEyeCare()
        {
            var requestedInterval = SelectedEyeCareInterval();
            var currentInterval = _eyeCareState == null ? EyeCareRules.DefaultIntervalMinutes : _eyeCareState.IntervalMinutes;
            var updateEyeCare = requestedInterval != currentInterval;
            if (updateEyeCare && _eyeCareSyncRequired)
            {
                yield return SynchronizeEyeCare(0, _ => { });
                if (_eyeCareSyncRequired) { _settingsError.text = "请先同步护眼状态，再修改休息间隔。"; yield break; }
            }
            if (updateEyeCare)
            {
                bool account = false;
                yield return EnsureAccount(value => account = value);
                if (!account) { _settingsError.text = "请重新连接后再修改护眼休息间隔。"; yield break; }
                EyeCareResponse response = null;
                ApiError error = null;
                yield return _api.UpdateEyeCareInterval(requestedInterval, value => response = value, value => error = value);
                if (error != null)
                {
                    if (error.StatusCode == 409)
                    {
                        _eyeCareRestRequired = true;
                        yield return SynchronizeEyeCare(0, _ => { });
                        ShowEyeCareRest();
                    }
                    _settingsError.text = "护眼设置保存失败。" + Describe(error);
                    yield break;
                }

                if (response != null)
                {
                    if (_eyeCareState == null) _eyeCareState = new EyeCareLocalState();
                    var pending = _sessionStore.LoadAll(_accountKey, out _localWarning).Any(record =>
                        record.ApiBaseUrl == _settings.ApiBaseUrl && record.Submission != null && record.SyncStatus != "Uploaded");
                    EyeCareRules.MergeServerState(_eyeCareState, response.IntervalMinutes,
                        response.AccumulatedTrainingMilliseconds, response.RestUntilUtc, response.IsRestRequired,
                        response.TrainingEligibleAfterUtc, response.ServerTimeUtc, _clock.UtcNow, pending);
                    _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState);
                    RefreshEyeCareSettingsView();
                    UpdateEyeCareRestState();
                }
            }

            try
            {
                _settingsStore.Save(new ClientSettings
                {
                    ApiBaseUrl = _apiUrlInput.text, ExitKey = _exitKeyDraft, MouseSensitivity = _sensitivityDraft,
                    FullscreenMode = FullscreenModeValue(), ResolutionWidth = SelectedResolutionWidth(),
                    ResolutionHeight = SelectedResolutionHeight(), FrameRate = SelectedFrameRate()
                });
                _settings = _settingsStore.Load();
                InvalidateAccount();
                _settingsLoadWarning = null;
                _settingsError.text = string.Empty;
                ApplyDisplaySettings();
                _api = new ApiClient(_settings.ApiBaseUrl, _tokenProvider);
                CloseSettings();
                RefreshServiceAndConfigurations();
            }
            catch (Exception exception) { _settingsError.text = exception.Message; }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void StartDeveloperEyeCareRestPreview()
        {
            RunDeveloperEyeCareRestOperation(false);
        }

        private void ShortenDeveloperEyeCareRest()
        {
            RunDeveloperEyeCareRestOperation(true);
        }

        private void RunDeveloperEyeCareRestOperation(bool shorten)
        {
            var button = shorten ? _eyeCareShortenRestButton : _eyeCareRestPreviewButton;
            if (button != null) button.interactable = false;
            StartCoroutine(RunDeveloperEyeCareRestOperationRoutine(shorten, button));
        }

        private IEnumerator RunDeveloperEyeCareRestOperationRoutine(bool shorten, Button button)
        {
            bool account = false;
            yield return EnsureAccount(value => account = value);
            if (!account)
            {
                SetDeveloperEyeCareStatus(shorten, "请登录并连接本地开发 API 后再缩短休息时间。");
                if (button != null) button.interactable = true;
                yield break;
            }

            EyeCareResponse response = null;
            ApiError error = null;
            if (shorten)
                yield return _api.ShortenDeveloperEyeCareRest(value => response = value, value => error = value);
            else
                yield return _api.StartDeveloperEyeCareRestPreview(value => response = value, value => error = value);
            if (error != null || response == null)
            {
                if (error == null) SetDeveloperEyeCareStatus(shorten, "开发者护眼休息操作未返回状态。");
                else if (error.StatusCode == 404)
                    SetDeveloperEyeCareStatus(shorten, "开发者护眼休息功能未启用。请在本地 .env 中设置 EYECARE_TESTING_ENABLED=true，然后刷新 API。");
                else SetDeveloperEyeCareStatus(shorten, "开发者护眼休息操作失败：" + Describe(error));
                if (button != null) button.interactable = true;
                yield break;
            }

            if (_eyeCareState == null) _eyeCareState = new EyeCareLocalState();
            var pending = _sessionStore.LoadAll(_accountKey, out _localWarning).Any(record =>
                record.ApiBaseUrl == _settings.ApiBaseUrl && record.Submission != null && record.SyncStatus != "Uploaded");
            EyeCareRules.MergeServerState(_eyeCareState, response.IntervalMinutes,
                response.AccumulatedTrainingMilliseconds, response.RestUntilUtc, response.IsRestRequired,
                response.TrainingEligibleAfterUtc, response.ServerTimeUtc, _clock.UtcNow, pending);
            _eyeCareSyncRequired = false;
            try { _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState); }
            catch (Exception exception)
            { Debug.LogError("开发者护眼休息操作已完成，但无法保存本地状态：" + exception.Message); }
            if (!shorten) _developerEyeCareRestPreview = true;
            UpdateEyeCareRestState();
            if (_eyeCareRestRequired) ShowEyeCareRest();
            if (button != null) button.interactable = true;
        }

        private void SetDeveloperEyeCareStatus(bool shorten, string message)
        {
            var target = shorten ? _eyeCareStatus : _serviceStatus;
            if (target != null) target.text = message;
        }
#endif

        private void RefreshEyeCareSettingsView()
        {
            if (_eyeCareState == null) return;
            SetEyeCareInterval(_eyeCareState.IntervalMinutes);
            _eyeCareIntervalDropdown.interactable = !_eyeCareState.IsRestRequired(_clock.UtcNow) && !_eyeCareRestRequired;
            if (_eyeCareStatus != null)
                _eyeCareStatus.text = "每隔 " + _eyeCareState.IntervalMinutes + " 分钟需要休息一次，每次休息时长固定为五分钟。";
        }
    }
}
