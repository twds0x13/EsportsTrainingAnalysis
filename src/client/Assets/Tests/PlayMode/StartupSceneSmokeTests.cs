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
            Assert.IsNotNull(root);
            var chineseFont = Resources.Load<Font>("Fonts/SourceHanSansSC-Regular");
            Assert.IsNotNull(chineseFont, "The bundled Source Han Sans SC font must be available at runtime.");
            foreach (var label in root.GetComponentsInChildren<Text>(true))
                Assert.AreSame(chineseFont, label.font, "Every runtime UI label should use the bundled Chinese font.");
            var app = root == null ? null : root.GetComponent<StartupApplication>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Assert.IsNotNull(FindChild(root, "发起护眼 Button").GetComponent<Button>());
            Assert.IsNotNull(FindChild(root, "计时 1 秒 Button").GetComponent<Button>());
#endif
            Assert.IsNotNull(root);
            Assert.IsNotNull(root.GetComponent<StartupApplication>());
            Assert.IsNotNull(root.GetComponentInChildren<Canvas>());
            Assert.IsNotNull(root.GetComponentInChildren<Button>());
            var exerciseMode = FindChild(root, "训练模式").GetComponent<Dropdown>();
            CollectionAssert.AreEqual(new[] { "固定靶", "移动靶", "反应靶" }, exerciseMode.options.ConvertAll(option => option.text));
            var customize = FindChild(root, "Custom parameters").GetComponent<Toggle>();
            customize.isOn = true;
            Assert.IsTrue(FindChild(root, "目标直径（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "训练区域宽度（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "训练区域 X 轴偏移（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "训练区域 Y 轴偏移（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "准备时间（秒） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "结束条件").GetComponent<Dropdown>().interactable);
            exerciseMode.SetValueWithoutNotify(1);
            typeof(StartupApplication).GetMethod("FilterTrainingConfigurations", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            Assert.IsTrue(FindChild(root, "目标速度（米/秒） Input").activeSelf);
            Assert.IsTrue(FindChild(root, "采样间隔（毫秒） Input").activeSelf);
            Assert.IsTrue(FindChild(root, "轨迹").activeSelf);
            Assert.IsTrue(FindChild(root, "训练区域 X 轴偏移（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "结束条件").GetComponent<Dropdown>().interactable);
            exerciseMode.SetValueWithoutNotify(2);
            typeof(StartupApplication).GetMethod("FilterTrainingConfigurations", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            Assert.IsTrue(FindChild(root, "隐藏等待时间（毫秒） Input").activeSelf);
            Assert.IsTrue(FindChild(root, "训练区域高度（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "训练区域 Y 轴偏移（米） Input").GetComponent<InputField>().interactable);
            Assert.IsTrue(FindChild(root, "结束条件").GetComponent<Dropdown>().interactable);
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
                Assert.IsNotNull(GameObject.Find("登录 Button").GetComponent<Button>());
                Assert.IsNotNull(GameObject.Find("创建账号 Button").GetComponent<Button>());
                Assert.IsNotNull(GameObject.Find("退出客户端 Button").GetComponent<Button>());
                Assert.IsTrue(HasActiveText(root, "电竞训练分析"), "The login entry should identify the product.");
                Assert.IsNull(GameObject.Find("选择预设并配置 Button"));
                var sharedBackground = FindChild(root, "Shared Interface Background");
                Assert.AreEqual(0, sharedBackground.transform.GetSiblingIndex(), "The shared background must stay behind every global UI page.");
                yield break;
            }

            Assert.IsTrue(FindChild(root, "Home Page").activeInHierarchy);
            Assert.IsNotNull(GameObject.Find("退出客户端 Button").GetComponent<Button>());
            Assert.AreEqual(0, FindChild(root, "Shared Interface Background").transform.GetSiblingIndex());
            Click("选择预设并配置 Button");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(FindChild(root, "Configuration Page").activeInHierarchy);
            Click("返回 Button");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(FindChild(root, "Home Page").activeInHierarchy);
            Assert.IsTrue(GameObject.Find("选择预设并配置 Button").GetComponent<Button>().interactable);
            Assert.IsTrue(GameObject.Find("设置 Button").GetComponent<Button>().interactable);
            Assert.IsTrue(GameObject.Find("训练记录 Button").GetComponent<Button>().interactable);
            Click("设置 Button");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(FindChild(root, "Settings Page").activeInHierarchy);
            Assert.IsNotNull(FindChild(root, "全屏模式 Selection").GetComponent<Dropdown>());
            var resolutionDropdown = FindChild(root, "分辨率 Selection").GetComponent<Dropdown>();
            var expectedResolutions = new HashSet<string>();
            foreach (var resolution in Screen.resolutions) expectedResolutions.Add(resolution.width + "x" + resolution.height);
            Assert.AreEqual(expectedResolutions.Count + 1, resolutionDropdown.options.Count, "Resolution options should come from this host's Unity display list plus native resolution.");
            Assert.IsNotNull(FindChild(root, "帧率 Selection").GetComponent<Dropdown>());
            var keyBinding = FindChild(root, "退出 / 暂停按键 Key Binding").GetComponent<Button>();
            Assert.IsNotNull(keyBinding);
            keyBinding.onClick.Invoke();
            typeof(StartupApplication).GetField("_capturingKey", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(app, true);
            typeof(StartupApplication).GetMethod("UpdateTrainingWorkflow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
            Assert.IsTrue((bool)typeof(StartupApplication).GetField("_capturingKey", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(app));
            Click("返回 Button");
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
