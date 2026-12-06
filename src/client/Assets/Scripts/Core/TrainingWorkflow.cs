using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.EyeCare;
using EsportsTraining.Client.Persistence;
using EsportsTraining.Client.Session;
using EsportsTraining.Client.Training;
using EsportsTraining.Client.Training.MovingTarget;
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
        private AimTrainingArena _aimArena;
        private FixedTargetRound _round;
        private MovingTargetRound _movingRound;
        private ReactionTargetRound _reactionRound;
        private ReactionTargetPhase _lastReactionPhase;
        private string _activeExerciseType;
        private FixedTargetParameters _roundParameters;
        private MovingTargetParameters _movingParameters;
        private ReactionTargetParameters _reactionParameters;
        private int _preparationSeconds = 3;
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
            _eyeCareStore = new EyeCareStateStore(System.IO.Path.Combine(Application.persistentDataPath, "accounts"));
            ApplySelectedPreset();
        }
        private void InvalidateAccount()
        { _accountEpoch++; _accountKey = null; _accountToken = null; _accountServer = null; _viewEpoch++; _lastRecord = null; _eyeCareState = null; _eyeCareRestRequired = false; }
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
                _eyeCareState = _eyeCareStore.Load(_accountKey, _settings.ApiBaseUrl);
                var closedDuration = EyeCareRules.ApplyApplicationResume(_eyeCareState, _clock.UtcNow);
                _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState);
                _pendingEyeCareClosedDuration = closedDuration;
            }
            catch (Exception e) { _configurationList.text = "Local account partition failed: " + e.Message; done(false); yield break; }
            if (_pendingEyeCareClosedDuration > 0)
            {
                var closedDuration = _pendingEyeCareClosedDuration; _pendingEyeCareClosedDuration = 0;
                yield return SynchronizeEyeCare(closedDuration, null);
            }
            done(true);
        }
        private long _pendingEyeCareClosedDuration;
        private void StartSelectedTraining()
        {
            if (_eyeCareRestRequired || (_eyeCareState != null && _eyeCareState.IsRestRequired(_clock.UtcNow)))
            { ShowEyeCareRest(); return; }
            if (_eyeCareSyncRequired)
            { _setupHint.text = "Synchronize eye-care status with the server before starting training."; return; }
            if (_creating || _uploadBusy || HasArena() || _fixedConfigurations.Count == 0) return;
            try
            {
                var preset = _fixedConfigurations[Mathf.Clamp(_presetDropdown.value, 0, _fixedConfigurations.Count - 1)];
                var exercise = preset.ExerciseType;
                var custom = _customToggle.isOn;
                var endType = custom ? (_endConditionDropdown.value == 0 ? "Countdown" : "TargetCount") : preset.EndConditionType;
                var endValue = custom ? int.Parse(_endValueInput.text, CultureInfo.InvariantCulture) : preset.EndConditionValue;
                JObject customSnapshot = null;
                if (custom)
                {
                    var diameter = ParseFloat(_diameterInput.text);
                    var distance = ParseFloat(_distanceInput.text);
                    var width = ParseFloat(_widthInput.text);
                    var height = ParseFloat(_heightInput.text);
                    var offsetX = ParseFloat(_offsetXInput.text);
                    var offsetY = ParseFloat(_offsetYInput.text);
                    var preparation = int.Parse(_preparationInput.text, CultureInfo.InvariantCulture);
                    if (exercise == "FixedTarget")
                    {
                        var parameters = FixedTargetParameters.Parse(preset.Snapshot);
                        parameters.TargetDiameterMeters = diameter; parameters.DistanceMeters = distance;
                        parameters.AreaWidthMeters = width; parameters.AreaHeightMeters = height;
                        parameters.CenterXMeters = offsetX; parameters.CenterYMeters = offsetY; parameters.PreparationSeconds = preparation;
                        parameters.Validate(); new FixedTargetRound(endType, endValue, 0); customSnapshot = JObject.FromObject(parameters);
                    }
                    else if (exercise == "MovingTarget")
                    {
                        var parameters = MovingTargetParameters.Parse(preset.Snapshot);
                        parameters.TargetRadiusMeters = diameter / 2f; parameters.DistanceMeters = distance;
                        parameters.AreaWidthMeters = width; parameters.AreaHeightMeters = height;
                        parameters.CenterXMeters = offsetX; parameters.CenterYMeters = offsetY; parameters.PreparationSeconds = preparation;
                        parameters.SpeedMetersPerSecond = ParseFloat(_movingSpeedInput.text);
                        parameters.SampleIntervalMilliseconds = int.Parse(_sampleIntervalInput.text, CultureInfo.InvariantCulture);
                        parameters.TrajectoryType = _trajectoryDropdown.value == 1 ? "FixedPolyline" : _trajectoryDropdown.value == 2 ? "RandomBezier" : "RandomPolyline";
                        parameters.Validate(); new MovingTargetRound(parameters, endType, endValue, 0); customSnapshot = JObject.FromObject(parameters);
                    }
                    else if (exercise == "ReactionTarget")
                    {
                        var parameters = ReactionTargetParameters.Parse(preset.Snapshot);
                        parameters.TargetRadiusMeters = diameter / 2f; parameters.DistanceMeters = distance;
                        parameters.AreaWidthMeters = width; parameters.AreaHeightMeters = height;
                        parameters.CenterXMeters = offsetX; parameters.CenterYMeters = offsetY; parameters.PreparationSeconds = preparation;
                        parameters.HiddenWaitMilliseconds = int.Parse(_hiddenWaitInput.text, CultureInfo.InvariantCulture);
                        parameters.Validate(); new ReactionTargetRound(endType, endValue, parameters); customSnapshot = JObject.FromObject(parameters);
                    }
                    else throw new ArgumentException("Unsupported training mode.");
                }
                else
                {
                    if (exercise == "FixedTarget") new FixedTargetRound(endType, endValue, 0);
                    else if (exercise == "MovingTarget") new MovingTargetRound(MovingTargetParameters.Parse(preset.Snapshot), endType, endValue, 0);
                    else if (exercise == "ReactionTarget") new ReactionTargetRound(endType, endValue, ReactionTargetParameters.Parse(preset.Snapshot));
                    else throw new ArgumentException("Unsupported training mode.");
                }
                var request = new CreateSessionRequest
                {
                    SessionId = Guid.NewGuid(), ExerciseType = exercise,
                    EndConditionType = endType, EndConditionValue = endValue,
                    StandardConfigurationVersion = custom ? null : preset.Version,
                    CustomConfigurationSnapshot = customSnapshot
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
            if (session == null)
            {
                if (account && error != null && error.StatusCode == 409)
                {
                    yield return SynchronizeEyeCare(0, _ => { });
                    if (_eyeCareRestRequired) { ShowEyeCareRest(); yield break; }
                }
                _setupHint.text = account ? Describe(error) : "Sign in to an available server before starting.";
                yield break;
            }
            if (_flow.CurrentPage != AppPage.TrainingSetup) { _setupHint.text = "Session created; reopen training to start another run."; yield break; }
            try
            {
                _activeExerciseType = session.ExerciseType;
                _round = null; _movingRound = null; _reactionRound = null; _arena = null; _aimArena = null;
                if (session.ExerciseType == "FixedTarget")
                {
                    _roundParameters = FixedTargetParameters.Parse(session.ConfigurationSnapshot);
                    _preparationSeconds = _roundParameters.PreparationSeconds;
                    _round = new FixedTargetRound(session.EndConditionType, session.EndConditionValue, Guid.NewGuid().GetHashCode());
                    var go = new GameObject("Fixed Target Arena"); _arena = go.AddComponent<FixedTargetArena>(); _arena.Build(_roundParameters); _arena.View.rect = GetLetterboxViewport();
                }
                else if (session.ExerciseType == "MovingTarget")
                {
                    _movingParameters = MovingTargetParameters.Parse(session.ConfigurationSnapshot); _preparationSeconds = _movingParameters.PreparationSeconds;
                    _movingRound = new MovingTargetRound(_movingParameters, session.EndConditionType, session.EndConditionValue, Guid.NewGuid().GetHashCode());
                    var go = new GameObject("Moving Target Arena"); _aimArena = go.AddComponent<AimTrainingArena>(); _aimArena.Build(_movingParameters.AreaWidthMeters, _movingParameters.AreaHeightMeters, _movingParameters.TargetRadiusMeters, _movingParameters.DistanceMeters, _movingParameters.FieldOfViewDegrees, _movingParameters.CenterXMeters, _movingParameters.CenterYMeters); _aimArena.View.rect = GetLetterboxViewport();
                }
                else if (session.ExerciseType == "ReactionTarget")
                {
                    _reactionParameters = ReactionTargetParameters.Parse(session.ConfigurationSnapshot); _preparationSeconds = _reactionParameters.PreparationSeconds;
                    _reactionRound = new ReactionTargetRound(session.EndConditionType, session.EndConditionValue, _reactionParameters); _lastReactionPhase = ReactionTargetPhase.NotStarted;
                    var go = new GameObject("Reaction Target Arena"); _aimArena = go.AddComponent<AimTrainingArena>(); _aimArena.Build(_reactionParameters.AreaWidthMeters, _reactionParameters.AreaHeightMeters, _reactionParameters.TargetRadiusMeters, _reactionParameters.DistanceMeters, _reactionParameters.FieldOfViewDegrees, _reactionParameters.CenterXMeters, _reactionParameters.CenterYMeters); _aimArena.View.rect = GetLetterboxViewport();
                }
                else throw new ArgumentException("Unsupported exercise type returned by server.");
                _activeRecord = new LocalSessionRecord { SessionId = session.SessionId, AccountKey = _accountKey, ExerciseType = session.ExerciseType,
                    ConfigurationVersion = session.ConfigurationVersion, ConfigurationSnapshot = session.ConfigurationSnapshot, Session = session,
                    ApiBaseUrl = _settings.ApiBaseUrl, SyncStatus = "NotQueued" };
                _sessionStore.Save(_activeRecord);
                _connectivity = new ConnectivityLogTracker(); _roundEnding = false; _preparationPaused = false;
                _preparationPauseTotal = 0; _lastCheckpoint = 0; _preparationStamp = _clock.GetMonotonicTimestamp();
                NavigateTo(AppPage.Training); SetGroupVisible(_pauseGroup, false); CaptureCursor(true);
            }
            catch (Exception e) { DisposeArena(); _setupHint.text = "Could not start training: " + e.Message; }
        }
private long Elapsed(long stamp)
        { return SystemClientTimeSource.ElapsedMilliseconds(_clock, stamp, _clock.GetMonotonicTimestamp()); }
        private void UpdateTrainingWorkflow()
        {
            UpdateEyeCareWorkflow();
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
                if (HasArena()) { if (_pauseGroup.gameObject.activeSelf) ResumeTraining(); else PauseForFocusLoss(); }
                else if (_flow.CurrentPage == AppPage.Settings) CloseSettings();
                else if (_profileGroup.gameObject.activeSelf) ShowProfile(false);
                else if (_flow.CurrentPage == AppPage.TrainingSetup) GoHome();
                else if (_flow.CurrentPage != AppPage.Home) NavigateTo(AppPage.Home);
                return;
            }
            if (!HasArena() || _roundEnding || _pauseGroup.gameObject.activeSelf) return;
            if (!RoundStarted())
            {
                var remaining = _preparationSeconds - (Elapsed(_preparationStamp) - _preparationPauseTotal) / 1000d;
                _hud.text = "PREPARE  " + Math.Max(1, Math.Ceiling(remaining)) + "    |    " + _settings.ExitKey + " / Esc: pause & exit";
                if (remaining <= 0)
                {
                    _roundStartStamp = _clock.GetMonotonicTimestamp(); _roundStartedUtc = DateTimeOffset.UtcNow;
                    StartRoundModel(); if (_preparationPaused) { PauseRound(0); ResumeRound(0); }
                    _connectivity.Observe(ConnectivityState.Connected, 0, _roundStartedUtc);
                    if (_arena != null) _arena.ShowTarget(_round.TargetIndex);
                    else if (_movingRound != null) _aimArena.PlaceTarget(_movingRound.TargetPosition);
                    else SyncReactionTarget();
                    SaveCheckpoint(); _heartbeat = StartCoroutine(ObserveConnectivity());
                }
                return;
            }
            var elapsed = Elapsed(_roundStartStamp);
            if (_round != null) _round.Advance(elapsed);
            var mouse = Mouse.current;
            var inputReady = UnityEngine.Time.frameCount > _inputBlockedThroughFrame;
            if (_round != null)
            {
                if (!RoundFinished() && mouse != null && inputReady)
                {
                    _arena.Look(mouse.delta.ReadValue(), _settings.MouseSensitivity);
                    if (mouse.leftButton.wasPressedThisFrame) { _round.Click(_arena.IsAimOnTarget(), elapsed); _arena.ShowTarget(_round.TargetIndex); }
                }
            }
            else if (_movingRound != null)
            {
                if (!RoundFinished() && mouse != null && inputReady) _aimArena.Look(mouse.delta.ReadValue(), _settings.MouseSensitivity);
                var activeSampleTime = _movingRound.ActiveTimeAt(elapsed); _aimArena.RecordAim(activeSampleTime);
                _movingRound.Advance(elapsed, _aimArena.AimAt); _aimArena.PlaceTarget(_movingRound.TargetPosition);
                if (!RoundFinished() && mouse != null && inputReady && mouse.leftButton.wasPressedThisFrame)
                    _movingRound.Click(_aimArena.AimPositionMeters(), elapsed);
            }
            else if (_reactionRound != null)
            {
                if (!RoundFinished() && mouse != null && inputReady) _aimArena.Look(mouse.delta.ReadValue(), _settings.MouseSensitivity);
                AdvanceReaction(elapsed);
                if (!RoundFinished() && mouse != null && inputReady && mouse.leftButton.wasPressedThisFrame)
                {
                    var accepted = _reactionRound.Click(elapsed, _aimArena.IsAimOnTarget(_aimArena.AimPositionMeters()));
                    if (accepted) _aimArena.HideTarget();
                }
                SyncReactionTarget();
            }
            var session = _activeRecord.Session;
            var activeMs = RoundActiveDuration(); var hits = RoundHits(); var misses = RoundMisses();
            var progress = session.EndConditionType == "Countdown" ? Math.Max(0, session.EndConditionValue - activeMs / 1000d).ToString("0.0", CultureInfo.InvariantCulture) + "s left" : hits + " / " + session.EndConditionValue + " hits";
            var total = hits + misses;
            _hud.text = progress + " | Hits " + hits + " Misses " + misses + " Accuracy " + (total == 0 ? 0 : hits / (double)total).ToString("P0") +
             " | " + (RoundPauseOccurred() ? "INVALID (paused)" : "") + " " + _settings.ExitKey + " / Esc: pause";
            if (elapsed - _lastCheckpoint >= 2000) SaveCheckpoint();
            if (RoundFinished()) CompleteRound();
        }
        private bool HasArena() { return _arena != null || _aimArena != null; }
        private bool RoundStarted() { return _round != null ? _round.Started : _movingRound != null ? _movingRound.Started : _reactionRound != null && _reactionRound.Started; }
        private bool RoundFinished() { return _round != null ? _round.Finished : _movingRound != null ? _movingRound.Finished : _reactionRound != null && _reactionRound.Finished; }
        private bool RoundPauseOccurred() { return _round != null ? _round.PauseOccurred : _movingRound != null ? _movingRound.PauseOccurred : _reactionRound != null && _reactionRound.PauseOccurred; }
        private long RoundActiveDuration() { return _round != null ? _round.ActiveDurationMs : _movingRound != null ? _movingRound.ActiveDurationMs : _reactionRound != null ? _reactionRound.ActiveDurationMs : 0; }
        private long RoundHits() { return _round != null ? _round.Hits : _movingRound != null ? _movingRound.Hits : _reactionRound != null ? _reactionRound.Hits : 0; }
        private long RoundMisses() { return _round != null ? _round.Misses : _movingRound != null ? _movingRound.Misses : _reactionRound != null ? _reactionRound.Misses : 0; }
        private void StartRoundModel() { if (_round != null) _round.Start(0); else if (_movingRound != null) _movingRound.Start(0); else _reactionRound.Start(0); }
        private void PauseRound(long elapsed)
        {
            if (_round != null) _round.Pause(elapsed);
            else if (_movingRound != null) { if (_aimArena != null) _movingRound.Advance(elapsed, _aimArena.AimAt); _movingRound.Pause(elapsed); }
            else _reactionRound.Pause(elapsed);
        }
        private void ResumeRound(long elapsed) { if (_round != null) _round.Resume(elapsed); else if (_movingRound != null) _movingRound.Resume(elapsed); else _reactionRound.Resume(elapsed); }
        private void AdvanceReaction(long elapsed)
        {
            if (_reactionRound == null) return;
            _reactionRound.Advance(elapsed);
            if (_reactionRound.Phase != _lastReactionPhase)
            {
                _lastReactionPhase = _reactionRound.Phase;
                if (_reactionRound.Phase == ReactionTargetPhase.TargetVisible) _aimArena.ShowRandomTarget();
                else _aimArena.HideTarget();
            }
        }
        private void SyncReactionTarget()
        {
            if (_reactionRound == null) return;
            if (_reactionRound.Phase == ReactionTargetPhase.TargetVisible && !_aimArena.TargetVisible) _aimArena.ShowRandomTarget();
            else if (_reactionRound.Phase != ReactionTargetPhase.TargetVisible && _aimArena.TargetVisible) _aimArena.HideTarget();
            _lastReactionPhase = _reactionRound.Phase;
        }
        private bool HasRoundPause() { return _round != null ? _round.Paused : _movingRound != null ? _movingRound.Paused : _reactionRound != null && _reactionRound.Paused; }

        private IEnumerator ObserveConnectivity()
        {
            while (HasArena() && !_roundEnding)
            {
                yield return new WaitForSecondsRealtime(5); if (!HasArena() || _roundEnding) yield break;
                bool connected = false; yield return new ApiClient(_settings.ApiBaseUrl, _tokenProvider, 3).CheckReadiness(() => connected = true, _ => { });
                if (!HasArena() || _roundEnding) yield break;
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
            if (!HasArena() || _roundEnding || _pauseGroup.gameObject.activeSelf) return;
            if (RoundStarted()) PauseRound(Elapsed(_roundStartStamp));
            else { _preparationPaused = true; _pausePreparationStamp = _clock.GetMonotonicTimestamp(); }
            _pauseMessage.text = "PAUSED\nThis run is invalid for rankings. Time and sampling are stopped.\nResume or end the run; your result will be saved.";
            SetGroupVisible(_pauseGroup, true); CaptureCursor(false); SaveCheckpoint();
        }
        private void ResumeTraining()
        {
            if (!HasArena()) return;
            if (RoundStarted()) ResumeRound(Elapsed(_roundStartStamp)); else _preparationPauseTotal += Elapsed(_pausePreparationStamp);
            SetGroupVisible(_pauseGroup, false); CaptureCursor(true); _inputBlockedThroughFrame = UnityEngine.Time.frameCount + 1;
        }
        private void EndEarly()
        {
            if (!HasArena()) return;
            if (!RoundStarted())
            {
                _roundStartedUtc = DateTimeOffset.UtcNow; _roundStartStamp = _clock.GetMonotonicTimestamp(); StartRoundModel();
                _connectivity.Observe(ConnectivityState.Connected, 0, _roundStartedUtc);
            }
            if (_round != null) _round.FinishEarly(Elapsed(_roundStartStamp)); else if (_movingRound != null) _movingRound.FinishEarly(Elapsed(_roundStartStamp)); else _reactionRound.FinishEarly(Elapsed(_roundStartStamp)); CompleteRound();
        }
        private void SaveCheckpoint()
        {
            if (_activeRecord == null || !RoundStarted() || _roundEnding) return;
            _lastCheckpoint = Elapsed(_roundStartStamp);
            _activeRecord.CheckpointStartedAtUtc = _roundStartedUtc; _activeRecord.CheckpointAtUtc = _roundStartedUtc.AddMilliseconds(_lastCheckpoint);
            _activeRecord.CheckpointActiveMs = RoundActiveDuration(); _activeRecord.CheckpointHits = RoundHits(); _activeRecord.CheckpointMisses = RoundMisses();
            _activeRecord.ConnectivityEvents = _connectivity.Events.Select(e => JObject.FromObject(e)).ToList();
            try { _sessionStore.Save(_activeRecord); }
            catch (Exception e)
            { PauseRound(Elapsed(_roundStartStamp)); SetGroupVisible(_pauseGroup, true); CaptureCursor(false); _pauseMessage.text = "Local save failed. Training paused.\n" + e.Message + "\nFree disk space before resuming."; }
        }
        private void CompleteRound()
        {
            _roundEnding = true; if (_heartbeat != null) { StopCoroutine(_heartbeat); _heartbeat = null; }
            var wall = Elapsed(_roundStartStamp);
            _activeRecord.Submission = new SubmitSessionResultRequest
            {
                StartedAtUtc = _roundStartedUtc,
                EndedAtUtc = _roundStartedUtc.AddMilliseconds(wall),
                ActiveDurationMs = Math.Min(RoundActiveDuration(), wall),
                ValidClickCount = RoundHits(),
                InvalidClickCount = RoundMisses(),
                PauseOccurred = RoundPauseOccurred(),
                ConnectivityLogComplete = _connectivity.Events.Count > 0,
                ExerciseMetrics = RoundMetrics()
            };
            _activeRecord.ConnectivityEvents = _connectivity.Events.Select(e => JObject.FromObject(e)).ToList();
            _activeRecord.ConnectivityLogComplete = _activeRecord.Submission.ConnectivityLogComplete;
            _activeRecord.Result = JObject.FromObject(_activeRecord.Submission); _activeRecord.SyncStatus = "Pending";
            _lastRecord = _activeRecord; _activeRecord = null; DisposeArena(); SetGroupVisible(_pauseGroup, false); NavigateTo(AppPage.Result);
            if (_eyeCareState != null)
            {
                try
                {
                    EyeCareRules.RecordSession(_eyeCareState, _lastRecord.SessionId, _lastRecord.Submission.ActiveDurationMs, _lastRecord.Submission.EndedAtUtc);
                    _eyeCareStore.Save(_accountKey, _settings.ApiBaseUrl, _eyeCareState);
                    if (_eyeCareState.IsRestRequired(_clock.UtcNow)) ShowEyeCareRest();
                }
                catch (Exception e) { Debug.LogError("Could not save local eye-care state; the server will enforce the synchronized rest policy. " + e.Message); }
            }
            try { _sessionStore.Save(_lastRecord); RenderResult(); UploadRecord(_lastRecord, RenderResult); }
            catch (Exception e) { _resultText.text = "Result is in memory. Local save failed: " + e.Message + "\nFree space and Retry upload before closing."; }
        }
        private Dictionary<string, decimal> RoundMetrics()
        {
            if (_round != null) return _round.Metrics();
            if (_movingRound != null) return _movingRound.Metrics();
            var values = new Dictionary<string, decimal>();
            if (_reactionRound != null && _reactionRound.AverageReactionTimeMs.HasValue)
            { values["averageReactionTimeMs"] = _reactionRound.AverageReactionTimeMs.Value; values["fastestReactionTimeMs"] = _reactionRound.FastestReactionTimeMs.Value; }
            return values;
        }
        private void PreserveInterruptedRound()
        { if (HasArena() && _activeRecord != null && RoundStarted()) { PauseRound(Elapsed(_roundStartStamp)); SaveCheckpoint(); } }
        private void DisposeArena()
        {
            CaptureCursor(false);
            if (_arena != null) { _arena.gameObject.SetActive(false); Destroy(_arena.gameObject); _arena = null; }
            if (_aimArena != null) { _aimArena.gameObject.SetActive(false); Destroy(_aimArena.gameObject); _aimArena = null; }
        }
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
