using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EsportsTraining.Client.Persistence
{
    public sealed class LocalSessionRecord
    {
        [JsonProperty("schemaVersion")] public int SchemaVersion { get; set; } = 1;
        [JsonProperty("sessionId")] public Guid SessionId { get; set; }
        [JsonProperty("accountKey")] public string AccountKey { get; set; }
        [JsonProperty("exerciseType")] public string ExerciseType { get; set; }
        [JsonProperty("configurationVersion")] public string ConfigurationVersion { get; set; }
        [JsonProperty("configurationSnapshot")] public JObject ConfigurationSnapshot { get; set; } = new JObject();
        [JsonProperty("result")] public JObject Result { get; set; }
        [JsonProperty("connectivityEvents")] public List<JObject> ConnectivityEvents { get; set; } = new List<JObject>();
        [JsonProperty("connectivityLogComplete")] public bool ConnectivityLogComplete { get; set; }
        [JsonProperty("syncStatus")] public string SyncStatus { get; set; } = "NotQueued";
        [JsonProperty("lastError")] public string LastError { get; set; }
    }

    public sealed class LocalSessionFileStore
    {
        private readonly string _rootDirectory;
        private readonly JsonSerializerSettings _settings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        public LocalSessionFileStore(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("Root directory is required.", nameof(rootDirectory));
            _rootDirectory = rootDirectory;
        }

        public string GetPath(string accountKey, Guid sessionId)
        {
            if (string.IsNullOrWhiteSpace(accountKey)) throw new ArgumentException("Account key is required.", nameof(accountKey));
            return Path.Combine(_rootDirectory, accountKey, "sessions", sessionId.ToString("D") + ".json");
        }

        public void Save(LocalSessionRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var path = GetPath(record.AccountKey, record.SessionId);
            var directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            var temporaryPath = path + ".tmp";
            var backupPath = path + ".bak";
            var json = JsonConvert.SerializeObject(record, _settings);
            File.WriteAllText(temporaryPath, json);

            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, backupPath, true);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
        }

        public LocalSessionRecord Load(string accountKey, Guid sessionId)
        {
            var path = GetPath(accountKey, sessionId);
            if (!File.Exists(path)) return null;
            return JsonConvert.DeserializeObject<LocalSessionRecord>(File.ReadAllText(path));
        }
    }
}
