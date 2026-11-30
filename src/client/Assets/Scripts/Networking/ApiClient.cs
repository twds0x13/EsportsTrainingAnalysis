using System;
using System.Collections;
using Newtonsoft.Json;
using UnityEngine;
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

        public ApiClient(string baseUrl, IAccessTokenProvider tokenProvider)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("Base URL is required.", nameof(baseUrl));
            _baseUrl = baseUrl.TrimEnd('/');
            _tokenProvider = tokenProvider;
        }

        public IEnumerator GetTrainingConfigurations(Action<TrainingConfigurationResponse[]> onSuccess, Action<ApiError> onFailure)
        {
            return Send("GET", "/api/v1/training-configs", null, onSuccess, onFailure);
        }

        public IEnumerator CreateSession(CreateSessionRequest request, Action<SessionHistoryResponse> onSuccess, Action<ApiError> onFailure)
        {
            return Send("POST", "/api/v1/sessions", JsonConvert.SerializeObject(request), onSuccess, onFailure);
        }

        public IEnumerator SubmitResult(Guid sessionId, SubmitSessionResultRequest request, Action<SessionHistoryResponse> onSuccess, Action<ApiError> onFailure)
        {
            return Send("POST", "/api/v1/sessions/" + sessionId.ToString("D") + "/result", JsonConvert.SerializeObject(request), onSuccess, onFailure);
        }

        public IEnumerator GetSession(Guid sessionId, Action<SessionHistoryResponse> onSuccess, Action<ApiError> onFailure)
        {
            return Send("GET", "/api/v1/sessions/" + sessionId.ToString("D"), null, onSuccess, onFailure);
        }

        private IEnumerator Send<T>(string method, string path, string body, Action<T> onSuccess, Action<ApiError> onFailure)
        {
            using (var request = new UnityWebRequest(_baseUrl + path, method))
            {
                if (!string.IsNullOrEmpty(body))
                {
                    var bodyBytes = System.Text.Encoding.UTF8.GetBytes(body);
                    request.uploadHandler = new UploadHandlerRaw(bodyBytes);
                    request.uploadHandler.contentType = "application/json";
                }

                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 15;
                var token = _tokenProvider == null ? null : _tokenProvider.GetAccessToken();
                if (!string.IsNullOrWhiteSpace(token)) request.SetRequestHeader("Authorization", "Bearer " + token);

                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    onFailure?.Invoke(new ApiError(request.responseCode, ExtractError(request)));
                    yield break;
                }

                try
                {
                    onSuccess?.Invoke(JsonConvert.DeserializeObject<T>(request.downloadHandler.text));
                }
                catch (Exception exception)
                {
                    onFailure?.Invoke(new ApiError(request.responseCode, "The server response could not be decoded: " + exception.Message));
                }
            }
        }

        private static string ExtractError(UnityWebRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.downloadHandler?.text)) return request.downloadHandler.text;
            return string.IsNullOrWhiteSpace(request.error) ? "The request failed." : request.error;
        }
    }
}
