using System;
using System.IO;
using Newtonsoft.Json;

namespace EsportsTraining.Client.Persistence
{
    public sealed class ClientSettings
    {
        [JsonProperty("apiBaseUrl")]
        public string ApiBaseUrl { get; set; } = "https://localhost:5080";

        public void Validate()
        {
            Uri uri;
            if (!Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new InvalidDataException("API base URL must be an absolute HTTPS URL without embedded credentials, a query or a fragment.");
            }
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
