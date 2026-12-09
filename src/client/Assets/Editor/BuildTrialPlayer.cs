using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace EsportsTraining.Client.Editor
{
    public static class BuildTrialPlayer
    {
        [MenuItem("Tools/Esports Training/Build Windows Trial")]
        public static void Windows()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            var output = Path.Combine(repository, ".artifacts", "windows-trial", "EsportsTraining.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Startup.unity" },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows trial build failed: " + report.summary.result);
            Debug.Log("Windows trial player built: " + output);
        }

        [MenuItem("Tools/Esports Training/Build Linux Trial")]
        public static void Linux()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            var output = Path.Combine(repository, ".artifacts", "linux-trial", "EsportsTraining.x86_64");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Startup.unity" },
                locationPathName = output,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Linux trial build failed: " + report.summary.result);
            Debug.Log("Linux trial player built: " + output);
        }
    }
}
