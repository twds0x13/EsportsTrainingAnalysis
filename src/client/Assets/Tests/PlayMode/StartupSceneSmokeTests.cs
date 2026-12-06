using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EsportsTraining.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using NUnit.Framework;

namespace EsportsTraining.Client.Tests
{
    public sealed class StartupSceneSmokeTests
    {
        [UnityTest]
        public IEnumerator StartupScene_BuildsInteractiveCurrentServiceUi()
        {
            var load = SceneManager.LoadSceneAsync("Startup", LoadSceneMode.Single);
            Assert.IsNotNull(load, "Startup must be included in Build Settings.");
            yield return load;
            yield return null;

            var root = GameObject.Find("Startup Application");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Assert.IsNotNull(FindChild(root, "开发者测试：立刻进入护眼休息（5:00） Button").GetComponent<Button>());
            Assert.IsNotNull(FindChild(root, "开发者：缩短计时至 0:01 Button").GetComponent<Button>());
#endif
            var app = root == null ? null : root.GetComponent<StartupApplication>();
            Assert.IsNotNull(root);
            Assert.IsNotNull(root.GetComponent<StartupApplication>());
            Assert.IsNotNull(root.GetComponentInChildren<Canvas>());
            Assert.IsNotNull(root.GetComponentInChildren<Button>());
            var exerciseMode = FindChild(root, "Training mode").GetComponent<Dropdown>();
            CollectionAssert.AreEqual(new[] { "Fixed target", "Moving target", "Reaction target" }, exerciseMode.options.ConvertAll(option => option.text));
            var customize = FindChild(root, "Custom parameters").GetComponent<Toggle>();
            customize.isOn = true;
            Assert.IsTrue(FindChild(root, "Target diameter m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "Area width m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "Area offset X m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "Area offset Y m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "Preparation s Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "End condition").GetComponent<Dropdown>().interactable);
            exerciseMode.SetValueWithoutNotify(1);
            typeof(StartupApplication).GetMethod("FilterTrainingConfigurations", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            Assert.IsTrue(FindChild(root, "Target speed m/s Input").activeSelf);
            Assert.IsTrue(FindChild(root, "Sample interval ms Input").activeSelf);
            Assert.IsTrue(FindChild(root, "Trajectory").activeSelf);
            Assert.IsTrue(FindChild(root, "Area offset X m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "End condition").GetComponent<Dropdown>().interactable);
            exerciseMode.SetValueWithoutNotify(2);
            typeof(StartupApplication).GetMethod("FilterTrainingConfigurations", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            Assert.IsTrue(FindChild(root, "Hidden wait ms Input").activeSelf);
            Assert.IsTrue(FindChild(root, "Area height m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "Area offset Y m Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "End condition").GetComponent<Dropdown>().interactable);
            Assert.IsNotNull(root.GetComponentInChildren<InputField>(true));
            Assert.IsNotNull(EventSystem.current);
            Assert.IsNotNull(EventSystem.current.GetComponent<InputSystemUIInputModule>());

            yield return new WaitForSeconds(0.4f);
            var authenticated = !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("ESPORTS_TRAINING_ACCESS_TOKEN"));
            if (!authenticated)
            {
                Assert.IsTrue(GameObject.Find("Login Page").activeInHierarchy, "Unauthenticated users must remain on the login page.");
                Assert.IsFalse(FindChild(root, "Home Page").activeInHierarchy);
                Assert.IsFalse(FindChild(root, "Configuration Page").activeInHierarchy);
                Assert.IsFalse(FindChild(root, "Settings Page").activeInHierarchy);
                Assert.IsNotNull(GameObject.Find("Sign in with Keycloak Button").GetComponent<Button>());
                Assert.IsNotNull(GameObject.Find("Create account Button").GetComponent<Button>());
                Assert.IsNotNull(GameObject.Find("Exit Button").GetComponent<Button>());
                Assert.IsFalse(HasActiveText(root, "ESPORTS TRAINING ANALYSIS"), "Login must not render the branded title in the top area.");
                Assert.IsNull(GameObject.Find("View training configurations Button"));
                var sharedBackground = FindChild(root, "Shared Interface Background");
                Assert.AreEqual(0, sharedBackground.transform.GetSiblingIndex(), "The shared background must stay behind every global UI page.");
                yield break;
            }

            Assert.IsTrue(FindChild(root, "Home Page").activeInHierarchy);
            Assert.IsNotNull(GameObject.Find("Exit Button").GetComponent<Button>());
            Assert.AreEqual(0, FindChild(root, "Shared Interface Background").transform.GetSiblingIndex());
            Click("View training configurations Button");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(FindChild(root, "Configuration Page").activeInHierarchy);
            Click("Back Button");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(FindChild(root, "Home Page").activeInHierarchy);
            Assert.IsTrue(GameObject.Find("View training configurations Button").GetComponent<Button>().interactable);
            Assert.IsTrue(GameObject.Find("Settings Button").GetComponent<Button>().interactable);
            Assert.IsTrue(GameObject.Find("History Button").GetComponent<Button>().interactable);
            Click("Settings Button");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(FindChild(root, "Settings Page").activeInHierarchy);
            Assert.IsNotNull(FindChild(root, "Fullscreen mode Selection").GetComponent<Dropdown>());
            var resolutionDropdown = FindChild(root, "Resolution Selection").GetComponent<Dropdown>();
            var expectedResolutions = new HashSet<string>();
            foreach (var resolution in Screen.resolutions) expectedResolutions.Add(resolution.width + "x" + resolution.height);
            Assert.AreEqual(expectedResolutions.Count + 1, resolutionDropdown.options.Count, "Resolution options should come from this host's Unity display list plus native resolution.");
            Assert.IsNotNull(FindChild(root, "Frame rate Selection").GetComponent<Dropdown>());
            var keyBinding = FindChild(root, "Exit / pause key Key Binding").GetComponent<Button>();
            Assert.IsNotNull(keyBinding);
            keyBinding.onClick.Invoke();
            typeof(StartupApplication).GetField("_capturingKey", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(app, true);
            typeof(StartupApplication).GetMethod("UpdateTrainingWorkflow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            Assert.IsTrue((bool)typeof(StartupApplication).GetField("_capturingKey", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(app));
            Click("Back Button");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(FindChild(root, "Home Page").activeInHierarchy);
        }

        private static bool HasActiveText(GameObject root, string value)
        {
            foreach (var text in root.GetComponentsInChildren<Text>(true))
                if (text.gameObject.activeInHierarchy && text.text == value) return true;
            return false;
        }

        private static GameObject FindChild(GameObject root, string objectName)
        {
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == objectName) return child.gameObject;
            Assert.Fail(objectName + " should exist.");
            return null;
        }

        private static void Click(string objectName)
        {
            var target = GameObject.Find(objectName);
            Assert.IsNotNull(target, objectName + " should exist.");
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute<IPointerClickHandler>(target, pointer, ExecuteEvents.pointerClickHandler);
        }
    }
}
