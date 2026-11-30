using System.Collections;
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
            Assert.IsNotNull(root.GetComponent<StartupApplication>());
            Assert.IsNotNull(root.GetComponentInChildren<Canvas>());
            Assert.IsNotNull(root.GetComponentInChildren<Button>());
            Assert.IsNotNull(root.GetComponentInChildren<InputField>(true));
            Assert.IsNotNull(EventSystem.current);
            Assert.IsNotNull(EventSystem.current.GetComponent<InputSystemUIInputModule>());

            yield return new WaitForSeconds(0.4f);
            Click("Settings Button");
            yield return new WaitForSeconds(0.25f);
            Assert.IsTrue(GameObject.Find("Settings Overlay").activeInHierarchy);
            Assert.IsTrue(root.GetComponentInChildren<InputField>(true).gameObject.activeInHierarchy);

            Click("Cancel Button");
            yield return new WaitForSeconds(0.2f);
            Click("View training configurations Button");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(GameObject.Find("Configuration Page").activeInHierarchy);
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
