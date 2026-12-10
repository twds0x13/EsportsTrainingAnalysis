using System.Collections.Generic;
using EsportsTraining.Client.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EsportsTraining.Client.Editor
{
    public static class PrepareSmokeTestScene
    {
        private const string ScenePath = "Assets/Scenes/Startup.unity";

        [MenuItem("Tools/Esports Training/Rebuild Startup Scene")]
        public static void Prepare()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera();
            new GameObject("Startup Application", typeof(StartupApplication));
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new System.InvalidOperationException("Could not save the startup scene to " + ScenePath);
            }
            AddSceneToBuildSettings();
            Debug.Log("Rebuilt the current HTTP API startup scene: " + ScenePath);
        }

        private static void CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.055f, 0.075f, 0.10f, 1f);
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var item in scenes)
            {
                if (item.path == ScenePath)
                {
                    item.enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
