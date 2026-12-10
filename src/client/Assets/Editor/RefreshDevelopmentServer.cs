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
            string lastFailure = "No readiness response was received.";
            while (stopwatch.Elapsed < ReadinessTimeout)
            {
                try
                {
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = Environment.OSVersion.Platform == PlatformID.Win32NT ? "curl.exe" : "curl",
                        Arguments = "--silent --show-error --fail --ssl-no-revoke --noproxy localhost,127.0.0.1 --connect-timeout 2 --max-time 5 --output " +
                            (Environment.OSVersion.Platform == PlatformID.Win32NT ? "NUL" : "/dev/null") +
                            " --write-out %{http_code} " + ReadinessUrl,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };

                    using (var process = Process.Start(startInfo))
                    {
                        if (process == null) throw new InvalidOperationException("curl could not be started.");
                        var outputTask = process.StandardOutput.ReadToEndAsync();
                        var errorTask = process.StandardError.ReadToEndAsync();
                        if (!process.WaitForExit(7000))
                        {
                            try { process.Kill(); } catch (InvalidOperationException) { }
                            throw new TimeoutException("curl exceeded its 7 second readiness request limit.");
                        }
                        Task.WaitAll(outputTask, errorTask);
                        var output = outputTask.Result.Trim();
                        var error = errorTask.Result.Trim();
                        if (process.ExitCode == 0 && output == "200") return;

                        lastFailure = "curl exit=" + process.ExitCode +
                            (string.IsNullOrEmpty(output) ? string.Empty : ", HTTP=" + output) +
                            (string.IsNullOrEmpty(error) ? string.Empty : ": " + error);
                        if (error.IndexOf("certificate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            error.IndexOf("schannel", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            error.IndexOf("revocation", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            throw new InvalidOperationException(
                                "HTTPS certificate validation failed. Import the local development root CA using deploy/README.md. " + lastFailure);
                        }
                    }
                }
                catch (System.ComponentModel.Win32Exception exception)
                {
                    throw new InvalidOperationException("curl was not found on PATH; install curl or add it to PATH.", exception);
                }
                catch (TimeoutException exception)
                {
                    lastFailure = exception.Message;
                }

                Thread.Sleep(1000);
            }

            throw new TimeoutException(
                "Docker Compose updated the API container, but " + ReadinessUrl +
                " did not return HTTP 200 within " + ReadinessTimeout.TotalSeconds + " seconds. Last probe: " + lastFailure);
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
