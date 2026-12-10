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
            if (r.Session != null && r.Session.Lifecycle == "Completed") return DisplayResultValidity(r.Session.ResultValidity) + " / " + DisplayRankingScope(r.Session.RankingScope ?? "unranked") +
             (r.Session.InvalidReasonCodes.Count == 0 ? "" : " / " + string.Join("、", r.Session.InvalidReasonCodes.Select(DisplayInvalidReason)));
            if (r.Submission == null) return "训练中断 / 无结果";
            if (r.Submission.PauseOccurred || !r.Submission.ConnectivityLogComplete) return "无效 / " + (r.Submission.PauseOccurred ? "已暂停" : "ConnectivityLogIncomplete") + " / 不计入排名";
            return "有效 / " + (IsDisconnected(r) || r.ConfigurationVersion.StartsWith("custom", StringComparison.OrdinalIgnoreCase) ? "仅本地" : "可参与全球排名（待确认）");
        }
        private void RenderResult()
        {
            if (_lastRecord == null) return;
            _resultText.text = DescribeRecord(_lastRecord) + "\n\n" + (_lastRecord.SyncStatus == "Uploaded" ? "已保存在本地并上传。" : "已保存在此设备。可在此处或训练记录页面重试上传。") +
             (string.IsNullOrEmpty(_lastRecord.LastError) ? "" : "\n" + _lastRecord.LastError);
            _retryResultButton.interactable = !_uploadBusy && _lastRecord.SyncStatus != "Uploaded";
            RenderResultPresentation();
        }
        private static string DisplayInvalidReason(string value)
        {
            switch (value) { case "Paused": return "训练已暂停"; case "ConnectivityLogIncomplete": return "网络状态日志不完整"; default: return value; }
        }
        private static string MetricsText(long hits, long misses, long ms, IDictionary<string, decimal> metrics, string exerciseType)
        {
            var total = hits + misses; decimal metric;
            var result = "有效训练时长：" + (ms / 1000d).ToString("0.000", CultureInfo.InvariantCulture) + " 秒\n总点击数：" + total + "     命中：" + hits + "     未命中：" + misses + "\n" +
                "总点击频率：" + (ms == 0 ? 0 : total * 60000m / ms).ToString("0.00", CultureInfo.InvariantCulture) + "     命中频率：" + (ms == 0 ? 0 : hits * 60000m / ms).ToString("0.00", CultureInfo.InvariantCulture) + "\n" +
                "命中率：" + (total == 0 ? 0 : hits / (decimal)total).ToString("P2", CultureInfo.InvariantCulture);
            if (metrics == null) return result;
            if (exerciseType == "FixedTarget") return result + "\n平均命中间隔：" + (metrics.TryGetValue("averageClickIntervalMs", out metric) ? metric.ToString("0.00", CultureInfo.InvariantCulture) + " 毫秒" : "—（命中次数少于 2 次）");
            if (exerciseType == "MovingTarget") return result + "\n准星覆盖率：" + (metrics.TryGetValue("crosshairCoverageRate", out metric) ? metric.ToString("P2", CultureInfo.InvariantCulture) : "—（没有采样数据）");
            if (exerciseType == "ReactionTarget")
            {
                var average = metrics.TryGetValue("averageReactionTimeMs", out metric) ? metric.ToString("0.00", CultureInfo.InvariantCulture) + " 毫秒" : "—（没有命中）";
                var fastest = metrics.TryGetValue("fastestReactionTimeMs", out metric) ? metric.ToString("0", CultureInfo.InvariantCulture) + " 毫秒" : "—（没有命中）";
                return result + "\n平均反应时间：" + average + "\n最快反应时间：" + fastest;
            }
            return result;
        }
        private string DescribeRecord(LocalSessionRecord r)
        {
            var s = r.Submission; if (s == null) return "没有可用的已完成训练结果。";
            return DisplayExerciseType(r.ExerciseType) + " | " + r.ConfigurationVersion + " | " + (r.Session == null ? "" : DisplayEndConditionType(r.Session.EndConditionType) + " " + r.Session.EndConditionValue) + "\n" +
             s.StartedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " 至 " + s.EndedAtUtc.ToLocalTime().ToString("HH:mm:ss") + "\n" +
             Qualification(r) + " | 上传状态：" + DisplaySyncStatus(r.SyncStatus) + "\n" + (r.WasInterrupted ? "已从中断状态恢复；数据截至最后一个保存点。\n" : "") +
             MetricsText(s.ValidClickCount, s.InvalidClickCount, s.ActiveDurationMs, s.ExerciseMetrics, r.ExerciseType) + "\n服务器接收状态：" +
             (r.Session?.ResultSubmittedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "未接收") + "\n训练参数：" + ParameterSummary(r.ConfigurationSnapshot);
        }
        private static string ParameterSummary(JObject p)
        {
            if (p == null) return "参数不可用";
            if (p["trajectoryType"] != null) return "区域 " + p["areaWidthMeters"] + " x " + p["areaHeightMeters"] + " 米 | 目标半径：" + p["targetRadiusMeters"] + " 米 | 速度：" + p["speedMetersPerSecond"] + " 米/秒 | 采样间隔：" + p["sampleIntervalMilliseconds"] + " 毫秒 | " + DisplayTrajectoryType((string)p["trajectoryType"]);
            if (p["hiddenWaitMilliseconds"] != null) return "隐藏等待时间：" + p["hiddenWaitMilliseconds"] + " 毫秒";
            return "距离：" + p["distanceMeters"] + " 米 | 直径：" + p["targetDiameterMeters"] + " 米 | 区域：" + p["areaWidthMeters"] + " x " + p["areaHeightMeters"] + " 米 | 偏移（" + p["centerXMeters"] + ", " + p["centerYMeters"] + "）米 | 视野：" + p["fieldOfViewDegrees"] + " 度";
        }
        private void UploadRecord(LocalSessionRecord record, Action complete)
        { if (record == null || _uploadBusy || record.SyncStatus == "Uploaded") return; StartCoroutine(UploadRecordCore(record, complete)); }
        private IEnumerator UploadRecordCore(LocalSessionRecord record, Action complete)
        {
            _uploadBusy = true; bool account = false; yield return EnsureAccount(ok => account = ok);
            if (!account || record.AccountKey != _accountKey || record.ApiBaseUrl != _settings.ApiBaseUrl || record.Submission == null)
            { record.LastError = "请使用原账号和 API 地址登录后上传。"; record.SyncStatus = "Failed"; try { _sessionStore.Save(record); } catch (Exception e) { record.LastError += " " + e.Message; } _uploadBusy = false; complete?.Invoke(); yield break; }
            ApiError error = null; SessionHistoryResponse existing = null; var api = _api;
            // Recover a lost result response before replaying any connection log, including after the expiry boundary.
            yield return api.GetSession(record.SessionId, r => existing = r, e => error = e);
            if (existing != null && existing.Lifecycle == "Completed") { record.Session = existing; record.SyncStatus = "Uploaded"; record.LastError = null; }
            else
            {
                error = null;
                try { record.SyncStatus = "Pending"; record.LastError = null; _sessionStore.Save(record); }
                catch (Exception e) { record.LastError = "保存失败：" + e.Message; _uploadBusy = false; complete?.Invoke(); yield break; }
                for (var offset = 0; offset < record.ConnectivityEvents.Count && error == null; offset += 100)
                {
                    var batch = new ConnectivityLogBatchRequest { Events = record.ConnectivityEvents.Skip(offset).Take(100).Select(e => e.ToObject<ConnectivityLogEventRequest>()).ToList() };
                    yield return api.AppendConnectivity(record.SessionId, batch, _ => { }, e => error = e);
                }
                if (error == null) yield return api.SubmitResult(record.SessionId, record.Submission, r => existing = r, e => error = e);
                if (error == null && existing != null) { record.Session = existing; record.SyncStatus = "Uploaded"; record.LastError = null; }
                else { record.SyncStatus = "Failed"; record.LastError = Describe(error); if (error != null && error.StatusCode == 410) _expiredUploads.Add(record.SessionId); }
            }
            try { _sessionStore.Save(record); } catch (Exception e) { record.LastError = "上传状态保存失败：" + e.Message; }
            if (record.SyncStatus == "Uploaded" && record.AccountKey == _accountKey && record.ApiBaseUrl == _settings.ApiBaseUrl)
                yield return SynchronizeEyeCare(0, _ => { });
            _uploadBusy = false; complete?.Invoke();
        }
        private static string Describe(ApiError e)
        { if (e == null) return "请求失败。"; var text = e.Message ?? "请求失败。"; return "HTTP " + e.StatusCode + ": " + (text.Length > 500 ? text.Substring(0, 500) : text); }
        private void OpenHistory()
        { if (_flow.CurrentPage != AppPage.History) NavigateTo(AppPage.History); if (_flow.CurrentPage == AppPage.History) LoadHistory(false); }
        private void LoadHistory(bool next) { if (!_uploadBusy) StartCoroutine(LoadHistoryCore(next)); }
        private bool DateRange(out DateTimeOffset? from, out DateTimeOffset? to)
        {
            from = null; to = null; DateTime parsed;
            if (!string.IsNullOrWhiteSpace(_fromInput.text))
            { if (!DateTime.TryParseExact(_fromInput.text, "年-月-日", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)) return false; from = new DateTimeOffset(parsed); }
            if (!string.IsNullOrWhiteSpace(_toInput.text))
            { if (!DateTime.TryParseExact(_toInput.text, "年-月-日", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)) return false; to = new DateTimeOffset(parsed); }
            return !from.HasValue || !to.HasValue || from.Value < to.Value;
        }
        private IEnumerator LoadHistoryCore(bool next)
        {
            var epoch = ++_viewEpoch; _historyStatus.text = "正在加载账号训练记录……"; bool account = false; yield return EnsureAccount(ok => account = ok);
            if (epoch != _viewEpoch) yield break;
            if (!account) { ClearRows(_historyRows); _historyStatus.text = "请先在训练页面登录。训练记录按已验证的账号隔离。"; yield break; }
            DateTimeOffset? from, to; if (!DateRange(out from, out to)) { _historyStatus.text = "日期格式请使用 年-月-日，且开始日期必须早于结束日期。"; yield break; }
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
             "\n" + Qualification(r) + " | " + DisplaySyncStatus(r.SyncStatus) + " | " + r.Submission.ValidClickCount + " 次命中", (Action)(() => ShowLocalDetails(record))));
            }
            foreach (var s in _historyRemote.Where(s => !local.ContainsKey(s.SessionId)))
            {
                var remote = s; merged.Add(Tuple.Create(s.ResultSubmittedAtUtc ?? s.EndedAtUtc ?? s.CreatedAtUtc, s.ConfigurationVersion + " | " + s.EndedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
             "\n" + DisplayResultValidity(s.ResultValidity) + " / " + DisplayRankingScope(s.RankingScope) + " | 已上传 | " + s.ValidClickCount + " 次命中", (Action)(() => ShowRemoteDetails(remote))));
            }
            var shown = merged.OrderByDescending(r => r.Item1).ThenBy(r => r.Item2, StringComparer.Ordinal).Skip(_historyOffset).Take(10).ToList();
            for (var i = 0; i < shown.Count; i++) { var item = shown[i]; Row(_historyRows, i, item.Item2, () => item.Item3()); }
            _historyNext.interactable = merged.Count > _historyOffset + 10 || !string.IsNullOrEmpty(_historyCursor);
            _historyStatus.text = (shown.Count == 0 ? "此日期范围内没有训练记录。" : "第 " + (_historyOffset / 10 + 1) + " — 详情：指标 / 上传状态") +
             (error == null ? "" : " 服务器不可用，当前显示本地数据。" + error) + (_localWarning == null ? "" : " " + _localWarning);
        }
        private void ShowLocalDetails(LocalSessionRecord record)
        {
            _historyStatus.text = "训练记录详情：" + record.ConfigurationVersion; ClearRows(_historyRows); var lines = DescribeRecord(record).Split('\n');
            for (var i = 0; i < lines.Length; i += 2) Row(_historyRows, i / 2, string.Join("\n", lines.Skip(i).Take(2)));
            if (record.SyncStatus != "Uploaded") Row(_historyRows, (lines.Length + 1) / 2, "请在 30 天有效期结束前重试上传。", () => UploadRecord(record, () => LoadHistory(false)));
        }
        private void ShowRemoteDetails(SessionHistoryResponse s)
        {
            ClearRows(_historyRows); _historyStatus.text = "服务器训练记录详情";
            Row(_historyRows, 0, s.ConfigurationVersion + " | " + DisplayEndConditionType(s.EndConditionType) + " " + s.EndConditionValue + " | " + DisplayResultValidity(s.ResultValidity) + " / " + DisplayRankingScope(s.RankingScope) + " / " + DisplaySyncStatus(s.SyncStatus));
            Row(_historyRows, 1, "开始时间：" + s.StartedAtUtc + "\n结束时间：" + s.EndedAtUtc + " | 服务器接收时间：" + s.ResultSubmittedAtUtc);
            var text = MetricsText(s.ValidClickCount ?? 0, s.InvalidClickCount ?? 0, s.ActiveDurationMs ?? 0, s.ExerciseMetrics, s.ExerciseType).Split('\n');
            for (var i = 0; i < text.Length; i += 2) Row(_historyRows, 2 + i / 2, string.Join("\n", text.Skip(i).Take(2)));
            Row(_historyRows, 5, "原因：" + string.Join("、", s.InvalidReasonCodes.Select(DisplayInvalidReason)) + "\n" + ParameterSummary(s.ConfigurationSnapshot));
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
