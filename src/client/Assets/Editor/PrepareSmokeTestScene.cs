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

        [MenuItem("Tools/Esports Training/Prepare Smoke Test Scene")]
        public static void Prepare()
        {
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Scene scene;

            if (sceneAsset == null)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    return;
                }

                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                CreateCamera();
                CreateConnectionPanel();

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    throw new System.InvalidOperationException(
                        "Could not save the smoke test scene to " + ScenePath);
                }
            }
            else
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                EnsureCamera(scene);
                EnsureConnectionPanel(scene);
                EditorSceneManager.SaveScene(scene);
            }

            AddSceneToBuildSettings();
            Debug.Log("Smoke test scene is ready: " + ScenePath);
        }

        private static void CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);

            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.09f, 0.11f, 0.14f);
        }

        private static void CreateConnectionPanel()
        {
            var panelObject = new GameObject("Connection Status Panel");
            panelObject.AddComponent<ConnectionStatusPanel>();
        }

        private static void EnsureCamera(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<Camera>() != null)
                {
                    return;
                }
            }

            CreateCamera();
        }

        private static void EnsureConnectionPanel(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<ConnectionStatusPanel>() != null)
                {
                    return;
                }
            }

            CreateConnectionPanel();
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);

            foreach (var scene in scenes)
            {
                if (scene.path == ScenePath)
                {
                    scene.enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }

            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
