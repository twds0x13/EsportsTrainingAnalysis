using System;
using System.IO;
using Newtonsoft.Json;

namespace EsportsTraining.Client.Persistence
{
    public sealed class ClientSettings
    {
        [JsonProperty("apiBaseUrl")]
        public string ApiBaseUrl { get; set; } = "https://localhost:5080";

        [JsonProperty("exitKey")] public string ExitKey { get; set; } = "Escape";
        [JsonProperty("mouseSensitivity")] public float MouseSensitivity { get; set; } = .10f;
        [JsonProperty("fullscreenMode")] public string FullscreenMode { get; set; } = "Borderless";
        [JsonProperty("resolutionWidth")] public int ResolutionWidth { get; set; }
        [JsonProperty("resolutionHeight")] public int ResolutionHeight { get; set; }
        [JsonProperty("frameRate")] public int FrameRate { get; set; } = -1;
        public static bool IsAllowedExitKey(string name)
        {
            UnityEngine.InputSystem.Key key;
            return Enum.TryParse(name, false, out key) && Enum.IsDefined(typeof(UnityEngine.InputSystem.Key), key) &&
                key != UnityEngine.InputSystem.Key.None && key != UnityEngine.InputSystem.Key.PrintScreen;
        }
        public static bool IsAllowedFullscreenMode(string name)
        {
            return name == "Borderless" || name == "Windowed";
        }
        public void Validate()
        {
            Uri uri;
            if (!Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new InvalidDataException("API base URL must be an absolute HTTPS URL without embedded credentials, a query or a fragment.");
            }
            if (!IsAllowedExitKey(ExitKey)) throw new InvalidDataException("Choose an available keyboard exit key.");
            if (!IsAllowedFullscreenMode(FullscreenMode)) throw new InvalidDataException("Choose borderless fullscreen or windowed mode.");
            if ((ResolutionWidth < 0) || (ResolutionHeight < 0) ||
                ((ResolutionWidth == 0) != (ResolutionHeight == 0)))
                throw new InvalidDataException("Resolution must be a valid display resolution or use the current display.");
            if (FrameRate != -1 && (FrameRate < 15 || FrameRate > 1000))
                throw new InvalidDataException("Frame rate must be Unlimited or between 15 and 1000 FPS.");
            if (float.IsNaN(MouseSensitivity) || float.IsInfinity(MouseSensitivity) || MouseSensitivity < .01f || MouseSensitivity > 1)
                throw new InvalidDataException("Mouse sensitivity must be between 0.01 and 1 degrees per pixel.");
            ApiBaseUrl = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }
    }

    public sealed class ClientSettingsStore
    {
        private readonly string _path;

        public ClientSettingsStore(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Settings path is required.", nameof(path));
            _path = path;
        }

        public ClientSettings Load()
        {
            var backupPath = _path + ".bak";
            if (!File.Exists(_path) && !File.Exists(backupPath)) return new ClientSettings();

            Exception primaryError = null;
            if (File.Exists(_path))
            {
                try { return Read(_path); }
                catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is JsonException || exception is ArgumentException)
                {
                    primaryError = exception;
                }
            }

            if (File.Exists(backupPath))
            {
                try
                {
                    var recovered = Read(backupPath);
                    File.Copy(backupPath, _path, true);
                    return recovered;
                }
                catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is JsonException || exception is ArgumentException)
                {
                    throw new InvalidDataException("Both client settings and their backup are invalid.", new AggregateException(primaryError ?? exception, exception));
                }
            }

            throw new InvalidDataException("Client settings are invalid and no backup is available.", primaryError);
        }

        public void Save(ClientSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var tempPath = _path + ".tmp";
            var backupPath = _path + ".bak";
            File.WriteAllText(tempPath, JsonConvert.SerializeObject(settings, Formatting.Indented));

            if (File.Exists(_path)) File.Replace(tempPath, _path, backupPath, true);
            else File.Move(tempPath, _path);
        }

        private static ClientSettings Read(string path)
        {
            var settings = JsonConvert.DeserializeObject<ClientSettings>(File.ReadAllText(path));
            if (settings == null) throw new InvalidDataException("Settings file is empty.");
            settings.Validate();
            return settings;
        }
    }
}
