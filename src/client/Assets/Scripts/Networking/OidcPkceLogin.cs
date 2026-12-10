using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace EsportsTraining.Client.Networking
{
    public sealed class OidcPkceLogin
    {
        private readonly string _authority;
        private readonly string _clientId;
        private readonly int _redirectPort;

        public OidcPkceLogin(string authority, string clientId, int redirectPort)
        {
            if (string.IsNullOrWhiteSpace(authority)) throw new ArgumentException("OIDC authority is required.", nameof(authority));
            if (string.IsNullOrWhiteSpace(clientId)) throw new ArgumentException("OIDC client ID is required.", nameof(clientId));
            if (redirectPort < 1024 || redirectPort > 65535) throw new ArgumentOutOfRangeException(nameof(redirectPort));
            _authority = authority.TrimEnd('/');
            _clientId = clientId;
            _redirectPort = redirectPort;
        }

        public IEnumerator Login(bool forceReauthentication, Action<string> onSuccess, Action<string> onFailure)
        {
            return Authenticate(false, forceReauthentication, onSuccess, onFailure);
        }

        public IEnumerator Register(Action<string> onSuccess, Action<string> onFailure)
        {
            return Authenticate(true, false, onSuccess, onFailure);
        }

        private IEnumerator Authenticate(bool register, bool forceReauthentication, Action<string> onSuccess, Action<string> onFailure)
        {
            var login = LoginCore(register, forceReauthentication, onSuccess, onFailure);
            using (var lifetime = (IDisposable)login)
            {
                while (true)
                {
                    bool hasNext;
                    // Advance inside the catch boundary; yield outside it to keep the iterator legal.
                    try { hasNext = login.MoveNext(); }
                    catch (HttpListenerException exception)
                    {
                        onFailure?.Invoke("Could not open the local OIDC callback: " + exception.Message);
                        yield break;
                    }
                    catch (Exception exception)
                    {
                        onFailure?.Invoke("OIDC login failed: " + exception.Message);
                        yield break;
                    }
                    if (!hasNext) yield break;
                    yield return login.Current;
                }
            }
        }

        private IEnumerator LoginCore(bool register, bool forceReauthentication, Action<string> onSuccess, Action<string> onFailure)
        {
            DiscoveryDocument discovery = null;
            using (var discoveryRequest = UnityWebRequest.Get(_authority + "/.well-known/openid-configuration"))
            {
                discoveryRequest.timeout = 15;
                yield return discoveryRequest.SendWebRequest();
                if (discoveryRequest.result != UnityWebRequest.Result.Success)
                {
                    onFailure?.Invoke("OIDC discovery failed: " + ExtractError(discoveryRequest));
                    yield break;
                }
                try { discovery = JsonConvert.DeserializeObject<DiscoveryDocument>(discoveryRequest.downloadHandler.text); }
                catch (Exception exception) { onFailure?.Invoke("OIDC discovery response could not be decoded: " + exception.Message); yield break; }
            }

            if (discovery == null || string.IsNullOrWhiteSpace(discovery.AuthorizationEndpoint) || string.IsNullOrWhiteSpace(discovery.TokenEndpoint))
            {
                onFailure?.Invoke("OIDC discovery did not contain authorization and token endpoints.");
                yield break;
            }

            var state = PkceUtility.CreateState();
            var verifier = PkceUtility.CreateCodeVerifier();
            var redirectUri = "http://127.0.0.1:" + _redirectPort + "/callback/";
            var listener = new HttpListener();
            listener.Prefixes.Add(redirectUri);

            try
            {
                listener.Start();
                var authorizationUrl = BuildAuthorizationUrl(
                    discovery.AuthorizationEndpoint,
                    _clientId,
                    redirectUri,
                    state,
                    PkceUtility.CreateCodeChallenge(verifier),
                    register,
                    forceReauthentication);
                Application.OpenURL(authorizationUrl);

                var callbackTask = listener.GetContextAsync();
                while (!callbackTask.IsCompleted) yield return null;
                var callback = callbackTask.Result;
                var query = ParseQuery(callback.Request.Url.Query);

                if (query.ContainsKey("error"))
                {
                    WriteBrowserResponse(callback.Response, "登录未完成", "请返回客户端重试登录。你可以关闭此页面。");
                    onFailure?.Invoke("OIDC login failed: " + GetValue(query, "error_description", GetValue(query, "error", "Unknown error.")));
                    yield break;
                }
                if (!query.ContainsKey("state") || !string.Equals(query["state"], state, StringComparison.Ordinal))
                {
                    WriteBrowserResponse(callback.Response, "无法确认此次登录", "登录请求不匹配。请返回客户端重新发起登录。");
                    onFailure?.Invoke("OIDC login returned an invalid state.");
                    yield break;
                }

                var code = GetValue(query, "code", null);
                if (string.IsNullOrWhiteSpace(code)) { WriteBrowserResponse(callback.Response, "登录未完成", "没有收到授权信息，请返回客户端重试。"); onFailure?.Invoke("OIDC login did not return an authorization code."); yield break; }

                WriteBrowserResponse(callback.Response, "请返回电竞训练分析", "客户端正在完成登录。最终结果将在客户端显示，你可以关闭此页面。");

                var form = "grant_type=authorization_code" +
                    "&client_id=" + Uri.EscapeDataString(_clientId) +
                    "&code=" + Uri.EscapeDataString(code) +
                    "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
                    "&code_verifier=" + Uri.EscapeDataString(verifier);
                using (var tokenRequest = new UnityWebRequest(discovery.TokenEndpoint, "POST"))
                {
                    tokenRequest.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(form));
                    tokenRequest.uploadHandler.contentType = "application/x-www-form-urlencoded";
                    tokenRequest.downloadHandler = new DownloadHandlerBuffer();
                    tokenRequest.timeout = 15;
                    yield return tokenRequest.SendWebRequest();
                    if (tokenRequest.result != UnityWebRequest.Result.Success) { onFailure?.Invoke("OIDC token exchange failed: " + ExtractError(tokenRequest)); yield break; }
                    TokenResponse tokenResponse;
                    try { tokenResponse = JsonConvert.DeserializeObject<TokenResponse>(tokenRequest.downloadHandler.text); }
                    catch (Exception exception) { onFailure?.Invoke("OIDC token response could not be decoded: " + exception.Message); yield break; }
                    if (tokenResponse == null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken)) { onFailure?.Invoke("OIDC token response did not contain an access token."); yield break; }
                    onSuccess?.Invoke(tokenResponse.AccessToken);
                }
            }
            finally
            {
                if (listener.IsListening) listener.Stop();
                listener.Close();
            }
        }

        private static string BuildAuthorizationUrl(string endpoint, string clientId, string redirectUri, string state, string codeChallenge, bool register, bool forceReauthentication)
        {
            var authorizationUrl = endpoint +
                "?client_id=" + Uri.EscapeDataString(clientId) +
                "&response_type=code" +
                "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
                "&scope=" + Uri.EscapeDataString("openid profile email") +
                "&state=" + Uri.EscapeDataString(state) +
                "&code_challenge=" + Uri.EscapeDataString(codeChallenge) +
                "&code_challenge_method=S256";
            if (register) return authorizationUrl + "&prompt=create";
            if (forceReauthentication) return authorizationUrl + "&prompt=login";
            return authorizationUrl;
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(query)) return values;
            var raw = query[0] == '?' ? query.Substring(1) : query;
            foreach (var pair in raw.Split('&'))
            {
                if (string.IsNullOrEmpty(pair)) continue;
                var separator = pair.IndexOf('=');
                var key = separator < 0 ? pair : pair.Substring(0, separator);
                var value = separator < 0 ? string.Empty : pair.Substring(separator + 1);
                values[WebUtility.UrlDecode(key)] = WebUtility.UrlDecode(value);
            }
            return values;
        }

        private static string GetValue(Dictionary<string, string> values, string key, string fallback)
        {
            string value;
            return values.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
        }

        private static void WriteBrowserResponse(HttpListenerResponse response, string title, string message)
        {
            var bytes = Encoding.UTF8.GetBytes(OidcBrowserPage.Build(title, message));
            response.ContentType = "text/html; charset=utf-8";
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.ContentLength64 = bytes.Length;
            using (var output = response.OutputStream) output.Write(bytes, 0, bytes.Length);
        }

        private static string ExtractError(UnityWebRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.downloadHandler?.text)) return request.downloadHandler.text;
            return string.IsNullOrWhiteSpace(request.error) ? "The request failed." : request.error;
        }

        private sealed class DiscoveryDocument
        {
            [JsonProperty("authorization_endpoint")] public string AuthorizationEndpoint { get; set; }
            [JsonProperty("token_endpoint")] public string TokenEndpoint { get; set; }
        }

        private sealed class TokenResponse
        {
            [JsonProperty("access_token")] public string AccessToken { get; set; }
        }
    }
}
