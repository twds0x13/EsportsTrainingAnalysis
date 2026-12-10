using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using EsportsTraining.Client.Networking;
using EsportsTraining.Client.Persistence;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace EsportsTraining.Client.Core
{
    public sealed partial class StartupApplication
    {
        private void OpenLeaderboards() { RebuildBoardConfigurations(); NavigateTo(AppPage.Leaderboard); if (_flow.CurrentPage == AppPage.Leaderboard) LoadLeaderboard(false); }
        private string[] BoardMetrics
        {
            get
            {
                if (_boardConfigurations.Count == 0) return new string[0];
                var config = _boardConfigurations[Mathf.Clamp(_boardConfigDropdown.value, 0, _boardConfigurations.Count - 1)];
                var values = new List<string> { config.EndConditionType == "TargetCount" ? "ActiveDurationMs" : "TargetCount", "ValidClickRate", "AllClicksPerMinute", "ValidClicksPerMinute" };
                if (config.ExerciseType == "FixedTarget") values.Add("AverageClickIntervalMs");
                else if (config.ExerciseType == "MovingTarget") values.Add("CrosshairCoverageRate");
                else if (config.ExerciseType == "ReactionTarget") { values.Add("AverageReactionTimeMs"); values.Add("FastestReactionTimeMs"); }
                return values.ToArray();
            }
        }
        private void RebuildBoardConfigurations()
        {
            _boardConfigurations.Clear(); _boardConfigurations.AddRange(_allConfigurations);
            if (_boardScopeDropdown.value == 1 && _accountKey != null && _sessionStore != null)
            {
                foreach (var record in _sessionStore.LoadAll(_accountKey, out _localWarning))
                {
                    if (record.ApiBaseUrl != _settings.ApiBaseUrl || record.Session == null || record.ConfigurationVersion != "custom") continue;
                    if (_boardConfigurations.Any(c => c.Version == "custom" && c.ExerciseType == record.Session.ExerciseType && c.EndConditionType == record.Session.EndConditionType &&
                     c.EndConditionValue == record.Session.EndConditionValue && JToken.DeepEquals(c.Snapshot, record.ConfigurationSnapshot))) continue;
                    _boardConfigurations.Add(new TrainingConfigurationResponse
                    {
                        ExerciseType = record.Session.ExerciseType,
                        Version = "custom",
                        EndConditionType = record.Session.EndConditionType,
                        EndConditionValue = record.Session.EndConditionValue,
                        Snapshot = record.ConfigurationSnapshot
                    });
                }
            }
            _boardConfigDropdown.ClearOptions();
            var labels = _boardConfigurations.Select(c => DisplayExerciseType(c.ExerciseType) + " | " + c.Version + " | " + c.EndConditionValue + " " + DisplayEndConditionType(c.EndConditionType) +
             (c.Version == "custom" ? " | " + CustomConfigurationLabel(c) : "")).ToList();
            if (labels.Count == 0) labels.Add("暂无预设"); _boardConfigDropdown.AddOptions(labels); _boardConfigDropdown.SetValueWithoutNotify(0);
            PopulateMetrics();
        }
        private static string CustomConfigurationLabel(TrainingConfigurationResponse config)
        {
            var diameter = config.Snapshot["targetDiameterMeters"] ?? (config.Snapshot["targetRadiusMeters"] == null ? null : JToken.FromObject((float)config.Snapshot["targetRadiusMeters"] * 2f));
            return "尺寸 " + diameter + " 米，距离 " + config.Snapshot["distanceMeters"] + " 米";
        }
        private void PopulateMetrics() { _metricDropdown.ClearOptions(); _metricDropdown.AddOptions(BoardMetrics.Select(DisplayMetricName).ToList()); _metricDropdown.SetValueWithoutNotify(0); }
        private void ClearBoard() { _viewEpoch++; _boardCursor = null; _boardLocalOffset = 0; if (_boardRows != null) ClearRows(_boardRows); if (_boardStatus != null) _boardStatus.text = "请选择筛选条件并点击“查看排名”。"; }
        private void LoadLeaderboard(bool next) { if (!_uploadBusy) StartCoroutine(LoadLeaderboardCore(next)); }
        private IEnumerator LoadLeaderboardCore(bool next)
        {
            var epoch = ++_viewEpoch; _boardStatus.text = "正在加载排名……"; bool account = false; yield return EnsureAccount(ok => account = ok); if (epoch != _viewEpoch) yield break;
            ClearRows(_boardRows);
            if (!account || _boardConfigurations.Count == 0) { _boardStatus.text = "请先登录并加载已发布的预设。"; yield break; }
            var config = _boardConfigurations[_boardConfigDropdown.value]; var metric = BoardMetrics[_metricDropdown.value];
            if (!next) { _boardCursor = null; _boardLocalOffset = 0; }
            var ascending = metric == "ActiveDurationMs" || metric == "AverageClickIntervalMs" || metric == "AverageReactionTimeMs" || metric == "FastestReactionTimeMs";
            if (_boardScopeDropdown.value == 0)
            {
                LeaderboardPage page = null; string error = null;
                yield return _api.GetLeaderboard(config, metric, _boardCursor, r => page = r, e => error = Describe(e)); if (epoch != _viewEpoch) yield break;
                if (page == null) { _boardStatus.text = error; yield break; }
                for (var i = 0; i < page.Items.Count; i++)
                { var r = page.Items[i]; Row(_boardRows, i, "#" + r.Rank + "   " + r.Nickname + " | " + ScoreText(metric, r.Score) + "\n" + r.ResultSubmittedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")); }
                _boardCursor = page.NextCursor; _boardNext.interactable = !string.IsNullOrEmpty(_boardCursor);
                _boardStatus.text = DisplayMetricName(metric) + " — " + (ascending ? "越低" : "越高") + " 越好。" + (page.Items.Count == 0 ? "暂无符合条件的成绩。" : "仅显示有效的在线标准训练成绩。并列成绩排名相同。");
            }
            else
            {
                if (next) _boardLocalOffset += 10;
                var records = _sessionStore.LoadAll(_accountKey, out _localWarning).Where(r => r.ApiBaseUrl == _settings.ApiBaseUrl && r.Submission != null && r.Session != null &&
                 r.Session.ExerciseType == config.ExerciseType && r.Session.EndConditionType == config.EndConditionType && r.Session.EndConditionValue == config.EndConditionValue && r.ConfigurationVersion == config.Version && JToken.DeepEquals(r.ConfigurationSnapshot, config.Snapshot) && !r.Submission.PauseOccurred && r.Submission.ConnectivityLogComplete && r.Session.ResultValidity != "Invalid" &&
                 HasLocalMetric(r, metric)).ToList();
                records = ascending ? records.OrderBy(r => Score(r, metric)).ThenBy(r => r.SessionId).ToList() : records.OrderByDescending(r => Score(r, metric)).ThenBy(r => r.SessionId).ToList();
                for (var i = _boardLocalOffset; i < Math.Min(records.Count, _boardLocalOffset + 10); i++)
                {
                    var r = records[i]; var score = Score(r, metric); var rank = 1 + records.Count(other => ascending ? Score(other, metric) < score : Score(other, metric) > score);
                    Row(_boardRows, i - _boardLocalOffset, "#" + rank + " 当前账号 | " + ScoreText(metric, score) + "\n" + r.Submission.EndedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " | " + DisplaySyncStatus(r.SyncStatus));
                }
                _boardNext.interactable = records.Count > _boardLocalOffset + 10;
                _boardStatus.text = DisplayMetricName(metric) + " — " + (ascending ? "越低" : "越高") + " 越好。仅限本设备 / 当前账号，且为相同预设。" + (records.Count == 0 ? "暂无有效成绩。" : "");
            }
        }
        private static string DisplayMetricName(string value)
        {
            switch (value) {
                case "ActiveDurationMs": return "有效训练时长"; case "TargetCount": return "目标数量"; case "ValidClickRate": return "有效点击率";
                case "AllClicksPerMinute": return "总点击频率"; case "ValidClicksPerMinute": return "有效点击频率"; case "AverageClickIntervalMs": return "平均点击间隔";
                case "CrosshairCoverageRate": return "准星覆盖率"; case "AverageReactionTimeMs": return "平均反应时间"; case "FastestReactionTimeMs": return "最快反应时间"; default: return value;
            }
        }
        private static decimal Score(LocalSessionRecord r, string metric)
        {
            var s = r.Submission;
            switch (metric)
            {
                case "TargetCount": return s.ValidClickCount;
                case "ActiveDurationMs": return s.ActiveDurationMs;
                case "ValidClickRate": return s.ValidClickCount + s.InvalidClickCount == 0 ? 0 : s.ValidClickCount / (decimal)(s.ValidClickCount + s.InvalidClickCount);
                case "ValidClicksPerMinute": return s.ActiveDurationMs == 0 ? 0 : s.ValidClickCount * 60000m / s.ActiveDurationMs;
                case "AllClicksPerMinute": return s.ActiveDurationMs == 0 ? 0 : (s.ValidClickCount + s.InvalidClickCount) * 60000m / s.ActiveDurationMs;
                case "AverageClickIntervalMs": return s.ExerciseMetrics["averageClickIntervalMs"];
                case "CrosshairCoverageRate": return s.ExerciseMetrics["crosshairCoverageRate"];
                case "AverageReactionTimeMs": return s.ExerciseMetrics["averageReactionTimeMs"];
                case "FastestReactionTimeMs": return s.ExerciseMetrics["fastestReactionTimeMs"];
                default: return 0;
            }
        }
        private static bool HasLocalMetric(LocalSessionRecord record, string metric)
        {
            var key = metric == "AverageClickIntervalMs" ? "averageClickIntervalMs" : metric == "CrosshairCoverageRate" ? "crosshairCoverageRate" : metric == "AverageReactionTimeMs" ? "averageReactionTimeMs" : metric == "FastestReactionTimeMs" ? "fastestReactionTimeMs" : null;
            return key == null || (record.Submission.ExerciseMetrics != null && record.Submission.ExerciseMetrics.ContainsKey(key));
        }
        private static string ScoreText(string metric, decimal score)
        { return metric == "ValidClickRate" || metric == "CrosshairCoverageRate" ? score.ToString("P2") : score.ToString("0.00") + (metric.EndsWith("Ms", StringComparison.Ordinal) ? " 毫秒" : metric.EndsWith("Minute", StringComparison.Ordinal) ? " 次/分钟" : " 次命中"); }
        private void OpenProfile()
        {
            if (!IsAuthenticated()) return;
            ShowProfile(true);
            StartCoroutine(LoadProfile());
        }
        private void ShowProfile(bool show, bool changeEpoch = true)
        { if (changeEpoch) _viewEpoch++; SetGroupVisible(_profileGroup, show); if (show) _profileGroup.transform.SetAsLastSibling(); }
        private IEnumerator LoadProfile()
        {
            var epoch = _viewEpoch; _profileStatus.text = "正在加载已验证账号……"; bool account = false; yield return EnsureAccount(ok => account = ok);
            if (epoch != _viewEpoch) yield break; if (!account) { _profileStatus.text = "请先在训练页面登录。"; yield break; }
            yield return _api.GetAccount(r => { if (epoch == _viewEpoch) { _nicknameInput.text = r.Nickname; _profileStatus.text = "公开昵称（允许重复），修改后需等待 30 秒才能再次修改。\n访问令牌仅保存在内存中；密码由 Keycloak 管理。"; } }, e => _profileStatus.text = Describe(e));
        }
        private void SaveNickname() { StartCoroutine(SaveNicknameCore()); }
        private IEnumerator SaveNicknameCore()
        {
            bool account = false; yield return EnsureAccount(ok => account = ok); if (!account) { _profileStatus.text = "请先登录。"; yield break; }
            yield return _api.SetNickname(_nicknameInput.text, r => _profileStatus.text = "昵称已保存：" + r.Nickname, e => _profileStatus.text = Describe(e));
        }
        private void SignOut()
        {
            if (_uploadBusy || _creating || _arena != null) return;
            _requireInteractiveLogin = true;
            _mutableTokenProvider = new MutableAccessTokenProvider(); _tokenProvider = _mutableTokenProvider; _api = new ApiClient(_settings.ApiBaseUrl, _tokenProvider);
            InvalidateAccount(); ShowProfile(false); ClearRows(_historyRows); ClearRows(_boardRows);
            SetGroupVisible(_configGroup, false);
            SetGroupVisible(_homeGroup, false);
            SetGroupVisible(_loginGroup, true);
            _loginStatus.text = "你已退出登录。请使用 Keycloak 登录以继续。";
        }
    }
}
