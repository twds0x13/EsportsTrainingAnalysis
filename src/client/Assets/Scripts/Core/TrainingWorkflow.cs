using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Persistence;
using EsportsTraining.Client.Session;
using EsportsTraining.Client.Training;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication
    {
        private readonly SystemClientTimeSource _clock = new SystemClientTimeSource();
        private LocalSessionFileStore _sessionStore;
        private string _accountKey, _accountToken, _accountServer;
        private int _accountEpoch, _viewEpoch;
        private bool _creating, _uploadBusy, _roundEnding, _preparationPaused;
        private FixedTargetArena _arena;
        private FixedTargetRound _round;
        private FixedTargetParameters _roundParameters;
        private ConnectivityLogTracker _connectivity;
        private LocalSessionRecord _activeRecord, _lastRecord;
        private long _roundStartStamp, _preparationStamp, _pausePreparationStamp, _preparationPauseTotal;
        private DateTimeOffset _roundStartedUtc;
        private long _lastCheckpoint;
        private int _inputBlockedThroughFrame;
        private Coroutine _heartbeat;
        private string _localWarning;
        private readonly HashSet<Guid> _expiredUploads = new HashSet<Guid>();
        private void InitializeTrainingWorkflow()
        {
            _sessionStore = new LocalSessionFileStore(System.IO.Path.Combine(Application.persistentDataPath, "accounts"));
            ApplySelectedPreset();
        }
        private void InvalidateAccount()
        { _accountEpoch++; _accountKey = null; _accountToken = null; _accountServer = null; _viewEpoch++; _lastRecord = null; }
        private IEnumerator EnsureAccount(Action<bool> done)
        {
            var token = _tokenProvider == null ? null : _tokenProvider.GetAccessToken();
            if (string.IsNullOrWhiteSpace(token)) { _configurationList.text = "Create an account or sign in before training."; done(false); yield break; }
            if (_accountKey != null && _accountToken == token && _accountServer == _settings.ApiBaseUrl) { done(true); yield break; }
            var epoch = _accountEpoch; bool success = false; string error = null;
            yield return _api.GetAccount(_ => success = true, e => error = Describe(e));
            if (epoch != _accountEpoch) { done(false); yield break; }
            if (!success) { _configurationList.text = error ?? "Could not verify account."; done(false); yield break; }
            try
            {
                // This JWT payload only selects a local partition after the server authenticated this exact token.
                var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/'); payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                var claims = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
                _accountKey = LocalAccountKey.FromExternalIdentity((string)claims["iss"], (string)claims["sub"]);
                _accountToken = token; _accountServer = _settings.ApiBaseUrl; RecoverInterruptedRecords();
            }
            catch (Exception e) { _configurationList.text = "Local account partition failed: " + e.Message; done(false); yield break; }
            done(true);
        }
        private void StartSelectedTraining()
        {
            if (_creating || _uploadBusy || _arena != null || _fixedConfigurations.Count == 0) return;
            try
            {
                var preset = _fixedConfigurations[_presetDropdown.value]; var parameters = FixedTargetParameters.Parse(preset.Snapshot);
                int endValue = preset.EndConditionValue;
                if (_customToggle.isOn)
                {
                    endValue = int.Parse(_endValueInput.text, CultureInfo.InvariantCulture);
                    parameters.TargetDiameterMeters = ParseFloat(_diameterInput.text); parameters.DistanceMeters = ParseFloat(_distanceInput.text);
                    parameters.AreaWidthMeters = ParseFloat(_widthInput.text); parameters.AreaHeightMeters = ParseFloat(_heightInput.text);
                    parameters.CenterXMeters = ParseFloat(_offsetXInput.text); parameters.CenterYMeters = ParseFloat(_offsetYInput.text);
                }
                parameters.Validate(); new FixedTargetRound(preset.EndConditionType, endValue, 0);
                var request = new CreateSessionRequest
                {
                    SessionId = Guid.NewGuid(),
                    ExerciseType = "FixedTarget",
                    EndConditionType = preset.EndConditionType,
                    EndConditionValue = endValue,
                    StandardConfigurationVersion = _customToggle.isOn ? null : preset.Version,
                    CustomConfigurationSnapshot = _customToggle.isOn ? JObject.FromObject(parameters) : null
                };
                StartCoroutine(CreateTraining(request));
            }
            catch (Exception e) { _setupHint.text = e.Message; }
        }
        private IEnumerator CreateTraining(CreateSessionRequest request)
        {
            _creating = true; _startButton.interactable = false; _signInButton.interactable = false; _registerButton.interactable = false;
            _setupHint.text = "Verifying account and creating online session...";
            bool account = false; yield return EnsureAccount(ok => account = ok);
            SessionHistoryResponse session = null; ApiError error = null;
            if (account)
            {
                for (var attempt = 0; attempt < 2 && session == null; attempt++)
                { error = null; yield return _api.CreateSession(request, r => session = r, e => error = e); if (error == null || error.StatusCode != 0) break; }
            }
            _creating = false; _startButton.interactable = true; _signInButton.interactable = true; _registerButton.interactable = true;
            if (session == null) { _setupHint.text = account ? Describe(error) : "Sign in to an available server before starting."; yield break; }
            if (_flow.CurrentPage != AppPage.TrainingSetup) { _setupHint.text = "Session created; reopen training to start another run."; yield break; }
            try
            {
                _roundParameters = FixedTargetParameters.Parse(session.ConfigurationSnapshot);
                _activeRecord = new LocalSessionRecord
                {
                    SessionId = session.SessionId,
                    AccountKey = _accountKey,
                    ExerciseType = "FixedTarget",
                    ConfigurationVersion = session.ConfigurationVersion,
                    ConfigurationSnapshot = session.ConfigurationSnapshot,
                    Session = session,
                    ApiBaseUrl = _settings.ApiBaseUrl,
                    SyncStatus = "NotQueued"
                };
                _sessionStore.Save(_activeRecord);
                _round = new FixedTargetRound(session.EndConditionType, session.EndConditionValue, Guid.NewGuid().GetHashCode());
                _connectivity = new ConnectivityLogTracker(); _roundEnding = false; _preparationPaused = false;
                _preparationPauseTotal = 0; _lastCheckpoint = 0; _preparationStamp = _clock.GetMonotonicTimestamp();
                var go = new GameObject("Fixed Target Arena"); _arena = go.AddComponent<FixedTargetArena>(); _arena.Build(_roundParameters); _arena.View.rect = GetLetterboxViewport();
                NavigateTo(AppPage.Training); SetGroupVisible(_pauseGroup, false); CaptureCursor(true);
            }
            catch (Exception e) { DisposeArena(); _setupHint.text = "Could not start training: " + e.Message; }
        }
        private long Elapsed(long stamp)
        { return SystemClientTimeSource.ElapsedMilliseconds(_clock, stamp, _clock.GetMonotonicTimestamp()); }
        private void UpdateTrainingWorkflow()
        {
            if (_settings == null) return;
            var keyboard = Keyboard.current;
            if (_capturingKey)
            {
                if (keyboard != null)
                {
                    foreach (var key in keyboard.allKeys)
                    {
                        if (key == null || !key.wasPressedThisFrame) continue;
                        if (key.keyCode != Key.Escape && ClientSettings.IsAllowedExitKey(key.keyCode.ToString()))
                            _exitKeyDraft = key.keyCode.ToString();
                        _capturingKey = false;
                        if (_exitKeyText != null) _exitKeyText.text = "Exit / pause key: " + _exitKeyDraft;
                        break;
                    }
                }
                return;
            }
            Key exitKey; Enum.TryParse(_settings.ExitKey, out exitKey);
            var exiting = keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || (exitKey != Key.None && keyboard[exitKey].wasPressedThisFrame));
            if (exiting)
            {
                if (_arena != null) { if (_pauseGroup.gameObject.activeSelf) ResumeTraining(); else PauseForFocusLoss(); }
                else if (_flow.CurrentPage == AppPage.Settings) CloseSettings();
                else if (_profileGroup.gameObject.activeSelf) ShowProfile(false);
                else if (_flow.CurrentPage == AppPage.TrainingSetup) GoHome();
                else if (_flow.CurrentPage != AppPage.Home) NavigateTo(AppPage.Home);
                return;
            }
            if (_arena == null || _roundEnding || _pauseGroup.gameObject.activeSelf) return;
            if (!_round.Started)
            {
                var remaining = _roundParameters.PreparationSeconds - (Elapsed(_preparationStamp) - _preparationPauseTotal) / 1000d;
                _hud.text = "PREPARE  " + Math.Max(1, Math.Ceiling(remaining)) + "    |    " + _settings.ExitKey + " / Esc: pause & exit";
                if (remaining <= 0)
                {
                    _roundStartStamp = _clock.GetMonotonicTimestamp(); _roundStartedUtc = DateTimeOffset.UtcNow;
                    _round.Start(0); if (_preparationPaused) { _round.Pause(0); _round.Resume(0); }
                    _connectivity.Observe(ConnectivityState.Connected, 0, _roundStartedUtc);
                    _arena.ShowTarget(_round.TargetIndex); SaveCheckpoint(); _heartbeat = StartCoroutine(ObserveConnectivity());
                }
                return;
            }
            var elapsed = Elapsed(_roundStartStamp); _round.Advance(elapsed);
            if (!_round.Finished && Mouse.current != null && UnityEngine.Time.frameCount > _inputBlockedThroughFrame)
            {
                _arena.Look(Mouse.current.delta.ReadValue(), _settings.MouseSensitivity);
                if (Mouse.current.leftButton.wasPressedThisFrame)
                { _round.Click(_arena.IsAimOnTarget(), elapsed); _arena.ShowTarget(_round.TargetIndex); }
            }
            var session = _activeRecord.Session;
            var progress = session.EndConditionType == "Countdown" ? Math.Max(0, session.EndConditionValue - _round.ActiveDurationMs / 1000d).ToString("0.0", CultureInfo.InvariantCulture) + "s left" : _round.Hits + " / " + session.EndConditionValue + " hits";
            var total = _round.Hits + _round.Misses;
            _hud.text = progress + " | Hits " + _round.Hits + " Misses " + _round.Misses + " Accuracy " + (total == 0 ? 0 : _round.Hits / (double)total).ToString("P0") +
             " | " + (_round.PauseOccurred ? "INVALID (paused)" : "") + " " + _settings.ExitKey + " / Esc: pause";
            if (elapsed - _lastCheckpoint >= 2000) SaveCheckpoint();
            if (_round.Finished) CompleteRound();
        }
        private IEnumerator ObserveConnectivity()
        {
            while (_arena != null && !_roundEnding)
            {
                yield return new WaitForSecondsRealtime(5); if (_arena == null || _roundEnding) yield break;
                bool connected = false; yield return new ApiClient(_settings.ApiBaseUrl, _tokenProvider, 3).CheckReadiness(() => connected = true, _ => { });
                if (_arena == null || _roundEnding) yield break;
                var elapsed = Elapsed(_roundStartStamp);
                _connectivity.Observe(connected ? ConnectivityState.Connected : ConnectivityState.Disconnected, elapsed, _roundStartedUtc.AddMilliseconds(elapsed)); SaveCheckpoint();
                if (connected && _connectivity.Events.Count > 0 && _connectivity.Events.Count <= 500)
                {
                    var batch = new ConnectivityLogBatchRequest { Events = _connectivity.Events.ToList() };
                    yield return _api.AppendConnectivity(_activeRecord.SessionId, batch, _ => { }, _ => { });
                }
            }
        }
        private void CaptureCursor(bool capture)
        { Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !capture; }
        private void PauseForFocusLoss()
        {
            if (_arena == null || _roundEnding || _pauseGroup.gameObject.activeSelf) return;
            if (_round.Started) _round.Pause(Elapsed(_roundStartStamp));
            else { _preparationPaused = true; _pausePreparationStamp = _clock.GetMonotonicTimestamp(); }
            _pauseMessage.text = "PAUSED\nThis run is invalid for rankings. Time and sampling are stopped.\nResume or end the run; your result will be saved.";
            SetGroupVisible(_pauseGroup, true); CaptureCursor(false); SaveCheckpoint();
        }
        private void ResumeTraining()
        {
            if (_arena == null) return;
            if (_round.Started) _round.Resume(Elapsed(_roundStartStamp)); else _preparationPauseTotal += Elapsed(_pausePreparationStamp);
            SetGroupVisible(_pauseGroup, false); CaptureCursor(true); _inputBlockedThroughFrame = UnityEngine.Time.frameCount + 1;
        }
        private void EndEarly()
        {
            if (_round == null) return;
            if (!_round.Started)
            {
                _roundStartedUtc = DateTimeOffset.UtcNow; _roundStartStamp = _clock.GetMonotonicTimestamp(); _round.Start(0);
                _connectivity.Observe(ConnectivityState.Connected, 0, _roundStartedUtc);
            }
            _round.FinishEarly(Elapsed(_roundStartStamp)); CompleteRound();
        }
        private void SaveCheckpoint()
        {
            if (_activeRecord == null || _round == null || !_round.Started || _roundEnding) return;
            _lastCheckpoint = Elapsed(_roundStartStamp);
            _activeRecord.CheckpointStartedAtUtc = _roundStartedUtc; _activeRecord.CheckpointAtUtc = _roundStartedUtc.AddMilliseconds(_lastCheckpoint);
            _activeRecord.CheckpointActiveMs = _round.ActiveDurationMs; _activeRecord.CheckpointHits = _round.Hits; _activeRecord.CheckpointMisses = _round.Misses;
            _activeRecord.ConnectivityEvents = _connectivity.Events.Select(e => JObject.FromObject(e)).ToList();
            try { _sessionStore.Save(_activeRecord); }
            catch (Exception e)
            { _round.Pause(Elapsed(_roundStartStamp)); SetGroupVisible(_pauseGroup, true); CaptureCursor(false); _pauseMessage.text = "Local save failed. Training paused.\n" + e.Message + "\nFree disk space before resuming."; }
        }
        private void CompleteRound()
        {
            _roundEnding = true; if (_heartbeat != null) { StopCoroutine(_heartbeat); _heartbeat = null; }
            var wall = Elapsed(_roundStartStamp);
            _activeRecord.Submission = new SubmitSessionResultRequest
            {
                StartedAtUtc = _roundStartedUtc,
                EndedAtUtc = _roundStartedUtc.AddMilliseconds(wall),
                ActiveDurationMs = Math.Min(_round.ActiveDurationMs, wall),
                ValidClickCount = _round.Hits,
                InvalidClickCount = _round.Misses,
                PauseOccurred = _round.PauseOccurred,
                ConnectivityLogComplete = _connectivity.Events.Count > 0,
                ExerciseMetrics = _round.Metrics()
            };
            _activeRecord.ConnectivityEvents = _connectivity.Events.Select(e => JObject.FromObject(e)).ToList();
            _activeRecord.ConnectivityLogComplete = _activeRecord.Submission.ConnectivityLogComplete;
            _activeRecord.Result = JObject.FromObject(_activeRecord.Submission); _activeRecord.SyncStatus = "Pending";
            _lastRecord = _activeRecord; _activeRecord = null; DisposeArena(); SetGroupVisible(_pauseGroup, false); NavigateTo(AppPage.Result);
            try { _sessionStore.Save(_lastRecord); RenderResult(); UploadRecord(_lastRecord, RenderResult); }
            catch (Exception e) { _resultText.text = "Result is in memory. Local save failed: " + e.Message + "\nFree space and Retry upload before closing."; }
        }
        private void PreserveInterruptedRound()
        { if (_arena != null && _round != null && _activeRecord != null && _round.Started) { _round.Pause(Elapsed(_roundStartStamp)); SaveCheckpoint(); } }
        private void DisposeArena()
        { CaptureCursor(false); if (_arena != null) { _arena.gameObject.SetActive(false); Destroy(_arena.gameObject); _arena = null; } }
        private void RecoverInterruptedRecords()
        {
            foreach (var record in _sessionStore.LoadAll(_accountKey, out _localWarning))
            {
                if (record.Submission != null || record.Session == null || record.SyncStatus == "Uploaded") continue;
                var started = record.CheckpointStartedAtUtc ?? record.Session.CreatedAtUtc; var ended = record.CheckpointAtUtc ?? started;
                record.Submission = new SubmitSessionResultRequest
                {
                    StartedAtUtc = started,
                    EndedAtUtc = ended,
                    ActiveDurationMs = record.CheckpointActiveMs,
                    ValidClickCount = record.CheckpointHits,
                    InvalidClickCount = record.CheckpointMisses,
                    PauseOccurred = true,
                    ConnectivityLogComplete = false
                };
                record.WasInterrupted = true; record.Result = JObject.FromObject(record.Submission); record.SyncStatus = "Pending"; record.ConnectivityLogComplete = false; _sessionStore.Save(record);
            }
        }
    }
}
