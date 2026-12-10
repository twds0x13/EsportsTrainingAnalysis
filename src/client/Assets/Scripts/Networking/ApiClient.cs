using System;
using System.Collections;
using Newtonsoft.Json;
using UnityEngine.Networking;

namespace EsportsTraining.Client.Networking
{
    public interface IAccessTokenProvider
    {
        string GetAccessToken();
    }

    public sealed class ApiError
    {
        public long StatusCode { get; private set; }
        public string Message { get; private set; }

        public ApiError(long statusCode, string message)
        {
            StatusCode = statusCode;
            Message = message;
        }
    }

    public sealed class ApiClient
    {
        private readonly string _baseUrl;
        private readonly IAccessTokenProvider _tokenProvider;

        private readonly int _timeout;
        public ApiClient(string baseUrl, IAccessTokenProvider tokenProvider, int timeout = 15)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("Base URL is required.", nameof(baseUrl));
            if(timeout < 1 || timeout > 60) throw new ArgumentOutOfRangeException(nameof(timeout));
            _timeout = timeout;
            _baseUrl = baseUrl.TrimEnd('/');
            _tokenProvider = tokenProvider;
        }

        public IEnumerator CheckReadiness(Action onSuccess, Action<ApiError> onFailure)
        {
            return SendRaw("GET", "/health/ready", null, (_, __) => onSuccess?.Invoke(), onFailure);
        }

        public IEnumerator GetTrainingConfigurations(Action<TrainingConfigurationResponse[]> onSuccess, Action<ApiError> onFailure)
        {
            return SendJson("GET", "/api/v1/training-configs", null, onSuccess, onFailure);
        }

        public IEnumerator CreateSession(CreateSessionRequest request, Action<SessionHistoryResponse> onSuccess, Action<ApiError> onFailure)
        {
            return SendJson("POST", "/api/v1/sessions", JsonConvert.SerializeObject(request), onSuccess, onFailure);
        }

        public IEnumerator SubmitResult(Guid sessionId, SubmitSessionResultRequest request, Action<SessionHistoryResponse> onSuccess, Action<ApiError> onFailure)
        {
            return SendJson("POST", "/api/v1/sessions/" + sessionId.ToString("D") + "/result", JsonConvert.SerializeObject(request), onSuccess, onFailure);
        }

        public IEnumerator GetSession(Guid sessionId, Action<SessionHistoryResponse> onSuccess, Action<ApiError> onFailure)
        {
            return SendJson("GET", "/api/v1/sessions/" + sessionId.ToString("D"), null, onSuccess, onFailure);
        }

        public IEnumerator GetAccount(Action<AccountResponse> success, Action<ApiError> failure)
        { return SendJson("GET", "/api/v1/account", null, success, failure); }
        public IEnumerator GetEyeCare(Action<EyeCareResponse> success, Action<ApiError> failure)
        { return SendJson("GET", "/api/v1/account/eye-care", null, success, failure); }
        public IEnumerator UpdateEyeCareInterval(int intervalMinutes, Action<EyeCareResponse> success, Action<ApiError> failure)
        { return SendJson("PUT", "/api/v1/account/eye-care/settings", JsonConvert.SerializeObject(new { intervalMinutes }), success, failure); }
        public IEnumerator CompleteEyeCareRest(Action<EyeCareResponse> success, Action<ApiError> failure)
        { return SendJson("POST", "/api/v1/account/eye-care/complete-rest", "{}", success, failure); }
        public IEnumerator RecordApplicationResume(long closedDurationMilliseconds, Action<EyeCareResponse> success, Action<ApiError> failure)
        { return SendJson("POST", "/api/v1/account/eye-care/resume", JsonConvert.SerializeObject(new { closedDurationMilliseconds }), success, failure); }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public IEnumerator StartDeveloperEyeCareRestPreview(Action<EyeCareResponse> success, Action<ApiError> failure)
        { return SendJson("POST", "/api/v1/dev/eye-care/rest-preview", "{}", success, failure); }
        public IEnumerator ShortenDeveloperEyeCareRest(Action<EyeCareResponse> success, Action<ApiError> failure)
        { return SendJson("POST", "/api/v1/dev/eye-care/rest-preview/shorten", "{}", success, failure); }
#endif
        public IEnumerator SetNickname(string name, Action<AccountResponse> success, Action<ApiError> failure)
        { return SendJson("PUT", "/api/v1/account/nickname", JsonConvert.SerializeObject(new { nickname = name }), success, failure); }
        public IEnumerator GetHistory(string cursor, string from, string to, Action<SessionHistoryPage> success, Action<ApiError> failure)
        { return SendJson("GET", "/api/v1/sessions?pageSize=10"+Query("cursor",cursor)+Query("from",from)+Query("to",to), null, success, failure); }
        public IEnumerator GetLeaderboard(TrainingConfigurationResponse config, string metric, string cursor, Action<LeaderboardPage> success, Action<ApiError> failure)
        { return SendJson("GET", "/api/v1/leaderboards?exerciseType="+Uri.EscapeDataString(config.ExerciseType)+
            "&endConditionType="+Uri.EscapeDataString(config.EndConditionType)+"&configurationVersion="+Uri.EscapeDataString(config.Version)+
            "&metric="+Uri.EscapeDataString(metric)+"&pageSize=10"+Query("cursor",cursor), null, success, failure); }
        public IEnumerator AppendConnectivity(Guid id, ConnectivityLogBatchRequest batch, Action<ConnectivityAck> success, Action<ApiError> failure)
        { return SendJson("POST", "/api/v1/sessions/"+id.ToString("D")+"/connectivity-log", JsonConvert.SerializeObject(batch), success, failure); }

        private static string Query(string key,string value) { return string.IsNullOrEmpty(value)?"":"&"+key+"="+Uri.EscapeDataString(value); }

        private IEnumerator SendJson<T>(string method, string path, string body, Action<T> onSuccess, Action<ApiError> onFailure)
        {
            return SendRaw(method, path, body, (response, statusCode) =>
            {
                try
                {
                    onSuccess?.Invoke(JsonConvert.DeserializeObject<T>(response));
                }
                catch (Exception exception)
                {
                    onFailure?.Invoke(new ApiError(statusCode, "The server response could not be decoded: " + exception.Message));
                }
            }, onFailure);
        }

        private IEnumerator SendRaw(string method, string path, string body, Action<string, long> onSuccess, Action<ApiError> onFailure)
        {
            using (var request = new UnityWebRequest(_baseUrl + path, method))
            {
                if (!string.IsNullOrEmpty(body))
                {
                    request.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
                    request.uploadHandler.contentType = "application/json";
                }

                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = _timeout;
                var token = _tokenProvider == null ? null : _tokenProvider.GetAccessToken();
                if (!string.IsNullOrWhiteSpace(token)) request.SetRequestHeader("Authorization", "Bearer " + token);

                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    onFailure?.Invoke(new ApiError(request.responseCode, ExtractError(request)));
                    yield break;
                }

                onSuccess?.Invoke(request.downloadHandler.text, request.responseCode);
            }
        }

        private static string ExtractError(UnityWebRequest request)
        {
            if (request.responseCode >= 500) return "The server could not complete the request. Check the API logs.";
            if (!string.IsNullOrWhiteSpace(request.downloadHandler?.text)) return request.downloadHandler.text;
            return string.IsNullOrWhiteSpace(request.error) ? "The request failed." : request.error;
        }
    }
}
