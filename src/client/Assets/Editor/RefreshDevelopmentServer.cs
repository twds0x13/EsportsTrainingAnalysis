using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace EsportsTraining.Client.Editor
{
    public static class RefreshDevelopmentServer
    {
        private const string ReadinessUrl = "https://localhost:5080/health/ready";
        private static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(60);
        private static Task<string> _refreshTask;
        private static bool _buildAfterRefresh;

        [MenuItem("Tools/Esports Training/Refresh Docker Server")]
        public static void RefreshOnly()
        {
            BeginRefresh(buildAfterRefresh: false);
        }

        [MenuItem("Tools/Esports Training/Build Windows Trial (Refresh Server First)")]
        public static void RefreshThenBuildWindowsTrial()
        {
            BeginRefresh(buildAfterRefresh: true);
        }

        private static void BeginRefresh(bool buildAfterRefresh)
        {
            if (_refreshTask != null)
            {
                EditorUtility.DisplayDialog("Docker server refresh", "A server refresh is already running.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(
                    "Refresh Docker API",
                    "This rebuilds and recreates the Docker API container. Active API requests may be interrupted briefly. Continue?",
                    "Refresh",
                    "Cancel")) return;

            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            _buildAfterRefresh = buildAfterRefresh;
            _refreshTask = Task.Run(() => RefreshDockerApi(repository));
            EditorUtility.DisplayProgressBar("Docker API refresh", "Building/recreating the API container and waiting for readiness...", 0.5f);
            EditorApplication.update += PollRefresh;
        }

        // Runs off the editor thread so Unity remains responsive during the Docker build.
        private static string RefreshDockerApi(string repository)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "docker",
                Arguments = "compose --env-file .env -f deploy/compose.yaml up --build --detach api",
                WorkingDirectory = repository,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            string standardOutput;
            string standardError;
            using (var process = Process.Start(startInfo))
            {
                if (process == null) throw new InvalidOperationException("Docker Compose could not be started.");
                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                Task.WaitAll(outputTask, errorTask);
                standardOutput = outputTask.Result;
                standardError = errorTask.Result;
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "Docker API refresh failed (exit " + process.ExitCode + ").\n" + standardOutput + "\n" + standardError);
                }
            }

            WaitForApiReadiness();
            return standardOutput + (string.IsNullOrWhiteSpace(standardError) ? string.Empty : "\n" + standardError);
        }

        private static void WaitForApiReadiness()
        {
            var stopwatch = Stopwatch.StartNew();
            WebException lastConnectionError = null;
            while (stopwatch.Elapsed < ReadinessTimeout)
            {
                try
                {
                    var request = (HttpWebRequest)WebRequest.Create(ReadinessUrl);
                    request.Method = "GET";
                    request.Timeout = 2000;
                    request.ReadWriteTimeout = 2000;
                    using (var response = (HttpWebResponse)request.GetResponse())
                    {
                        if (response.StatusCode == HttpStatusCode.OK) return;
                        throw new InvalidOperationException("API readiness returned HTTP " + (int)response.StatusCode + ".");
                    }
                }
                catch (WebException exception)
                {
                    if (exception.Status == WebExceptionStatus.TrustFailure ||
                        exception.Status == WebExceptionStatus.SecureChannelFailure)
                    {
                        throw new InvalidOperationException(
                            "The API HTTPS certificate is not trusted. Import the local development root CA using deploy/README.md; certificate validation is not bypassed.",
                            exception);
                    }
                    lastConnectionError = exception;
                    Thread.Sleep(1000);
                }
            }

            throw new TimeoutException(
                "Docker Compose updated the API container, but it did not become ready within " +
                ReadinessTimeout.TotalSeconds + " seconds.", lastConnectionError);
        }

        private static void PollRefresh()
        {
            if (_refreshTask == null) return;
            if (!_refreshTask.IsCompleted) return;

            EditorApplication.update -= PollRefresh;
            EditorUtility.ClearProgressBar();
            var refresh = _refreshTask;
            _refreshTask = null;
            try
            {
                var output = refresh.GetAwaiter().GetResult();
                UnityEngine.Debug.Log("Docker API refresh succeeded at " + ReadinessUrl + "\n" + output);
                if (_buildAfterRefresh) BuildTrialPlayer.Windows();
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogException(exception);
                EditorUtility.DisplayDialog(
                    "Docker API refresh failed",
                    exception.GetBaseException().Message + "\n\nThe Windows trial build was not started.",
                    "OK");
            }
            finally { _buildAfterRefresh = false; }
        }
    }
}
