using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace EsportsTraining.Client.Core
{
    public sealed class ConnectionStatusPanel : MonoBehaviour
    {
        [SerializeField]
        private string _readinessUrl = "https://localhost:5080/health/ready";

        private string _status = "Checking API and PostgreSQL...";
        private bool _isChecking;
        private GUIStyle _headingStyle;
        private GUIStyle _statusStyle;

        private void Start()
        {
            CheckConnection();
        }

        private void OnGUI()
        {
            if (_headingStyle == null)
            {
                _headingStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                _statusStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 16,
                    wordWrap = true,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            var panel = new Rect(
                (Screen.width - 520f) / 2f,
                (Screen.height - 240f) / 2f,
                520f,
                240f);

            GUILayout.BeginArea(panel, GUI.skin.box);
            GUILayout.Space(24f);
            GUILayout.Label("ESPORTS TRAINING ANALYSIS", _headingStyle);
            GUILayout.Space(18f);
            GUILayout.Label("Local service status", GUI.skin.label);
            GUILayout.Label(_status, _statusStyle);
            GUILayout.FlexibleSpace();

            var previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && !_isChecking;
            if (GUILayout.Button(_isChecking ? "Checking..." : "Retry connection", GUILayout.Height(40f)))
            {
                CheckConnection();
            }
            GUI.enabled = previousEnabled;
            GUILayout.Space(20f);
            GUILayout.EndArea();
        }

        private void CheckConnection()
        {
            if (!_isChecking)
            {
                StartCoroutine(CheckConnectionRoutine());
            }
        }

        private IEnumerator CheckConnectionRoutine()
        {
            _isChecking = true;
            _status = "Connecting to local API...";

            using (var request = UnityWebRequest.Get(_readinessUrl))
            {
                request.timeout = 5;
                yield return request.SendWebRequest();

                _status = request.result == UnityWebRequest.Result.Success
                    ? "API and PostgreSQL are ready."
                    : "Service unavailable. Start the local stack, then retry.\n" + request.error;
            }

            _isChecking = false;
        }
    }
}
