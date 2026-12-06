using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Persistence;
using Newtonsoft.Json.Linq;
namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication
    {
        private bool IsDisconnected(LocalSessionRecord r) { return r.ConnectivityEvents.Any(e => (int?)e["state"] == 2); }
        private string Qualification(LocalSessionRecord r)
        {
            if (r.Session != null && r.Session.Lifecycle == "Completed") return r.Session.ResultValidity + " / " + (r.Session.RankingScope ?? "unranked") +
             (r.Session.InvalidReasonCodes.Count == 0 ? "" : " / " + string.Join(", ", r.Session.InvalidReasonCodes));
            if (r.Submission == null) return "Interrupted / no result";
            if (r.Submission.PauseOccurred || !r.Submission.ConnectivityLogComplete) return "Invalid / " + (r.Submission.PauseOccurred ? "Paused" : "ConnectivityLogIncomplete") + " / unranked";
            return "Valid / " + (IsDisconnected(r) || r.ConfigurationVersion.StartsWith("custom", StringComparison.OrdinalIgnoreCase) ? "LocalOnly" : "GlobalEligible (awaiting confirmation)");
        }
        private void RenderResult()
        {
            if (_lastRecord == null) return;
            _resultText.text = DescribeRecord(_lastRecord) + "\n\n" + (_lastRecord.SyncStatus == "Uploaded" ? "Saved locally and uploaded." : "Saved on this device. Retry here or from History.") +
             (string.IsNullOrEmpty(_lastRecord.LastError) ? "" : "\n" + _lastRecord.LastError);
            _retryResultButton.interactable = !_uploadBusy && _lastRecord.SyncStatus != "Uploaded";
        }
        private static string MetricsText(long hits, long misses, long ms, IDictionary<string, decimal> metrics, string exerciseType)
        {
            var total = hits + misses; decimal metric;
            var result = "Active time: " + (ms / 1000d).ToString("0.000", CultureInfo.InvariantCulture) + " s\nAll clicks: " + total + "     Hits: " + hits + "     Misses: " + misses + "\n" +
                "All clicks/min: " + (ms == 0 ? 0 : total * 60000m / ms).ToString("0.00", CultureInfo.InvariantCulture) + "     Hits/min: " + (ms == 0 ? 0 : hits * 60000m / ms).ToString("0.00", CultureInfo.InvariantCulture) + "\n" +
                "Hit rate: " + (total == 0 ? 0 : hits / (decimal)total).ToString("P2", CultureInfo.InvariantCulture);
            if (metrics == null) return result;
            if (exerciseType == "FixedTarget") return result + "\nAverage hit interval: " + (metrics.TryGetValue("averageClickIntervalMs", out metric) ? metric.ToString("0.00", CultureInfo.InvariantCulture) + " ms" : "— (fewer than two hits)");
            if (exerciseType == "MovingTarget") return result + "\nCrosshair coverage: " + (metrics.TryGetValue("crosshairCoverageRate", out metric) ? metric.ToString("P2", CultureInfo.InvariantCulture) : "— (no samples)");
            if (exerciseType == "ReactionTarget")
            {
                var average = metrics.TryGetValue("averageReactionTimeMs", out metric) ? metric.ToString("0.00", CultureInfo.InvariantCulture) + " ms" : "— (no hits)";
                var fastest = metrics.TryGetValue("fastestReactionTimeMs", out metric) ? metric.ToString("0", CultureInfo.InvariantCulture) + " ms" : "— (no hits)";
                return result + "\nAverage reaction: " + average + "\nFastest reaction: " + fastest;
            }
            return result;
        }
        private string DescribeRecord(LocalSessionRecord r)
        {
            var s = r.Submission; if (s == null) return "No completed result is available.";
            return r.ConfigurationVersion + " | " + (r.Session == null ? "" : r.Session.EndConditionType + " " + r.Session.EndConditionValue) + "\n" +
             s.StartedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " to " + s.EndedAtUtc.ToLocalTime().ToString("HH:mm:ss") + "\n" +
             Qualification(r) + " | Upload: " + r.SyncStatus + "\n" + (r.WasInterrupted ? "Recovered after interruption; data stops at last checkpoint.\n" : "") +
             MetricsText(s.ValidClickCount, s.InvalidClickCount, s.ActiveDurationMs, s.ExerciseMetrics, r.ExerciseType) + "\nServer received: " +
             (r.Session?.ResultSubmittedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "not received") + "\nParameters: " + ParameterSummary(r.ConfigurationSnapshot);
        }
        private static string ParameterSummary(JObject p)
        {
            if (p == null) return "Parameters unavailable";
            if (p["trajectoryType"] != null) return "Area " + p["areaWidthMeters"] + " x " + p["areaHeightMeters"] + " m | target radius " + p["targetRadiusMeters"] + " m | speed " + p["speedMetersPerSecond"] + " m/s | samples " + p["sampleIntervalMilliseconds"] + " ms | " + p["trajectoryType"];
            if (p["hiddenWaitMilliseconds"] != null) return "Hidden wait " + p["hiddenWaitMilliseconds"] + " ms";
            return "Distance " + p["distanceMeters"] + " m | diameter " + p["targetDiameterMeters"] + " m | area " + p["areaWidthMeters"] + " x " + p["areaHeightMeters"] + " m | offset (" + p["centerXMeters"] + ", " + p["centerYMeters"] + ") m | FOV " + p["fieldOfViewDegrees"] + " deg";
        }
        private void UploadRecord(LocalSessionRecord record, Action complete)
        { if (record == null || _uploadBusy || record.SyncStatus == "Uploaded") return; StartCoroutine(UploadRecordCore(record, complete)); }
        private IEnumerator UploadRecordCore(LocalSessionRecord record, Action complete)
        {
            _uploadBusy = true; bool account = false; yield return EnsureAccount(ok => account = ok);
            if (!account || record.AccountKey != _accountKey || record.ApiBaseUrl != _settings.ApiBaseUrl || record.Submission == null)
            { record.LastError = "Sign in to the original account and API address to upload."; record.SyncStatus = "Failed"; try { _sessionStore.Save(record); } catch (Exception e) { record.LastError += " " + e.Message; } _uploadBusy = false; complete?.Invoke(); yield break; }
            ApiError error = null; SessionHistoryResponse existing = null; var api = _api;
            // Recover a lost result response before replaying any connection log, including after the expiry boundary.
            yield return api.GetSession(record.SessionId, r => existing = r, e => error = e);
            if (existing != null && existing.Lifecycle == "Completed") { record.Session = existing; record.SyncStatus = "Uploaded"; record.LastError = null; }
            else
            {
                error = null;
                try { record.SyncStatus = "Pending"; record.LastError = null; _sessionStore.Save(record); }
                catch (Exception e) { record.LastError = "Save failed: " + e.Message; _uploadBusy = false; complete?.Invoke(); yield break; }
                for (var offset = 0; offset < record.ConnectivityEvents.Count && error == null; offset += 100)
                {
                    var batch = new ConnectivityLogBatchRequest { Events = record.ConnectivityEvents.Skip(offset).Take(100).Select(e => e.ToObject<ConnectivityLogEventRequest>()).ToList() };
                    yield return api.AppendConnectivity(record.SessionId, batch, _ => { }, e => error = e);
                }
                if (error == null) yield return api.SubmitResult(record.SessionId, record.Submission, r => existing = r, e => error = e);
                if (error == null && existing != null) { record.Session = existing; record.SyncStatus = "Uploaded"; record.LastError = null; }
                else { record.SyncStatus = "Failed"; record.LastError = Describe(error); if (error != null && error.StatusCode == 410) _expiredUploads.Add(record.SessionId); }
            }
            try { _sessionStore.Save(record); } catch (Exception e) { record.LastError = "Upload state save failed: " + e.Message; }
            if (record.SyncStatus == "Uploaded" && record.AccountKey == _accountKey && record.ApiBaseUrl == _settings.ApiBaseUrl)
                yield return SynchronizeEyeCare(0, _ => { });
            _uploadBusy = false; complete?.Invoke();
        }
        private static string Describe(ApiError e)
        { if (e == null) return "Request failed."; var text = e.Message ?? "Request failed."; return "HTTP " + e.StatusCode + ": " + (text.Length > 500 ? text.Substring(0, 500) : text); }
        private void OpenHistory()
        { if (_flow.CurrentPage != AppPage.History) NavigateTo(AppPage.History); if (_flow.CurrentPage == AppPage.History) LoadHistory(false); }
        private void LoadHistory(bool next) { if (!_uploadBusy) StartCoroutine(LoadHistoryCore(next)); }
        private bool DateRange(out DateTimeOffset? from, out DateTimeOffset? to)
        {
            from = null; to = null; DateTime parsed;
            if (!string.IsNullOrWhiteSpace(_fromInput.text))
            { if (!DateTime.TryParseExact(_fromInput.text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)) return false; from = new DateTimeOffset(parsed); }
            if (!string.IsNullOrWhiteSpace(_toInput.text))
            { if (!DateTime.TryParseExact(_toInput.text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)) return false; to = new DateTimeOffset(parsed); }
            return !from.HasValue || !to.HasValue || from.Value < to.Value;
        }
        private IEnumerator LoadHistoryCore(bool next)
        {
            var epoch = ++_viewEpoch; _historyStatus.text = "Loading account history..."; bool account = false; yield return EnsureAccount(ok => account = ok);
            if (epoch != _viewEpoch) yield break;
            if (!account) { ClearRows(_historyRows); _historyStatus.text = "Sign in on the training page. Records are isolated by verified account."; yield break; }
            DateTimeOffset? from, to; if (!DateRange(out from, out to)) { _historyStatus.text = "Use yyyy-MM-dd dates, From < To."; yield break; }
            if (!next) { _historyCursor = null; _historyOffset = 0; _historyRemote.Clear(); } else _historyOffset += 10;
            string error = null; SessionHistoryPage page = null;
            if (!next || !string.IsNullOrEmpty(_historyCursor)) yield return _api.GetHistory(_historyCursor, from?.ToString("o"), to?.ToString("o"), r => page = r, e => error = Describe(e));
            if (epoch != _viewEpoch) yield break;
            if (page != null) { _historyRemote.AddRange(page.Items); _historyCursor = page.NextCursor; }
            var local = _sessionStore.LoadAll(_accountKey, out _localWarning).Where(r => r.ApiBaseUrl == _settings.ApiBaseUrl && r.Submission != null &&
             (!from.HasValue || r.Submission.EndedAtUtc >= from.Value) && (!to.HasValue || r.Submission.EndedAtUtc < to.Value)).ToDictionary(r => r.SessionId);
            ClearRows(_historyRows); var merged = new List<Tuple<DateTimeOffset, string, Action>>();
            foreach (var r in local.Values)
            {
                var record = r; merged.Add(Tuple.Create(r.Session?.ResultSubmittedAtUtc ?? r.Submission.EndedAtUtc, r.ConfigurationVersion + " | " + r.Submission.EndedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
             "\n" + Qualification(r) + " | " + r.SyncStatus + " | " + r.Submission.ValidClickCount + " hits", (Action)(() => ShowLocalDetails(record))));
            }
            foreach (var s in _historyRemote.Where(s => !local.ContainsKey(s.SessionId)))
            {
                var remote = s; merged.Add(Tuple.Create(s.ResultSubmittedAtUtc ?? s.EndedAtUtc ?? s.CreatedAtUtc, s.ConfigurationVersion + " | " + s.EndedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
             "\n" + s.ResultValidity + " / " + s.RankingScope + " | Uploaded | " + s.ValidClickCount + " hits", (Action)(() => ShowRemoteDetails(remote))));
            }
            var shown = merged.OrderByDescending(r => r.Item1).ThenBy(r => r.Item2, StringComparer.Ordinal).Skip(_historyOffset).Take(10).ToList();
            for (var i = 0; i < shown.Count; i++) { var item = shown[i]; Row(_historyRows, i, item.Item2, () => item.Item3()); }
            _historyNext.interactable = merged.Count > _historyOffset + 10 || !string.IsNullOrEmpty(_historyCursor);
            _historyStatus.text = (shown.Count == 0 ? "No results in this date range." : "Page " + (_historyOffset / 10 + 1) + " — Details: metrics / upload") +
             (error == null ? "" : " Server unavailable; showing local data. " + error) + (_localWarning == null ? "" : " " + _localWarning);
        }
        private void ShowLocalDetails(LocalSessionRecord record)
        {
            _historyStatus.text = "Details: " + record.ConfigurationVersion; ClearRows(_historyRows); var lines = DescribeRecord(record).Split('\n');
            for (var i = 0; i < lines.Length; i += 2) Row(_historyRows, i / 2, string.Join("\n", lines.Skip(i).Take(2)));
            if (record.SyncStatus != "Uploaded") Row(_historyRows, (lines.Length + 1) / 2, "Retry upload before the 30-day expiry.", () => UploadRecord(record, () => LoadHistory(false)));
        }
        private void ShowRemoteDetails(SessionHistoryResponse s)
        {
            ClearRows(_historyRows); _historyStatus.text = "Server result details";
            Row(_historyRows, 0, s.ConfigurationVersion + " | " + s.EndConditionType + " " + s.EndConditionValue + " | " + s.ResultValidity + " / " + s.RankingScope + " / " + s.SyncStatus);
            Row(_historyRows, 1, "Start: " + s.StartedAtUtc + "\nEnd: " + s.EndedAtUtc + " | received: " + s.ResultSubmittedAtUtc);
            var text = MetricsText(s.ValidClickCount ?? 0, s.InvalidClickCount ?? 0, s.ActiveDurationMs ?? 0, s.ExerciseMetrics, s.ExerciseType).Split('\n');
            for (var i = 0; i < text.Length; i += 2) Row(_historyRows, 2 + i / 2, string.Join("\n", text.Skip(i).Take(2)));
            Row(_historyRows, 5, "Reasons: " + string.Join(", ", s.InvalidReasonCodes) + "\n" + ParameterSummary(s.ConfigurationSnapshot));
        }
        private void UploadAllPending() { if (!_uploadBusy) StartCoroutine(UploadAllCore()); }
        private IEnumerator UploadAllCore()
        {
            _uploadBusy = true; bool account = false; yield return EnsureAccount(ok => account = ok); if (!account) { _uploadBusy = false; yield break; }
            foreach (var record in _sessionStore.LoadAll(_accountKey, out _localWarning).Where(r => r.ApiBaseUrl == _settings.ApiBaseUrl && r.Submission != null && r.SyncStatus != "Uploaded"))
            { if (_expiredUploads.Contains(record.SessionId)) continue; yield return UploadRecordCore(record, null); }
            _uploadBusy = false; LoadHistory(false);
        }
    }
}
