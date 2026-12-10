using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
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
        [JsonProperty("apiBaseUrl")] public string ApiBaseUrl { get; set; }
        [JsonProperty("session")] public Networking.SessionHistoryResponse Session { get; set; }
        [JsonProperty("submission")] public Networking.SubmitSessionResultRequest Submission { get; set; }
        [JsonProperty("checkpointAtUtc")] public DateTimeOffset? CheckpointAtUtc { get; set; }
        [JsonProperty("checkpointActiveMs")] public long CheckpointActiveMs { get; set; }
        [JsonProperty("checkpointHits")] public long CheckpointHits { get; set; }
        [JsonProperty("checkpointMisses")] public long CheckpointMisses { get; set; }
        [JsonProperty("checkpointStartedAtUtc")] public DateTimeOffset? CheckpointStartedAtUtc { get; set; }
        [JsonProperty("wasInterrupted")] public bool WasInterrupted { get; set; }
    }

    public sealed class LocalSessionFileStore
    {
        private static readonly Regex AccountKeyPattern = new Regex("^[0-9a-f]{64}$", RegexOptions.Compiled);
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
            if (string.IsNullOrWhiteSpace(accountKey) || !AccountKeyPattern.IsMatch(accountKey))
                throw new ArgumentException("Account key must be a lowercase SHA-256 hex value.", nameof(accountKey));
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
            File.WriteAllText(temporaryPath, JsonConvert.SerializeObject(record, _settings));

            if (File.Exists(path)) File.Replace(temporaryPath, path, backupPath, true);
            else File.Move(temporaryPath, path);
        }

        public LocalSessionRecord Load(string accountKey, Guid sessionId)
        {
            var path = GetPath(accountKey, sessionId);
            var backupPath = path + ".bak";
            if (!File.Exists(path) && !File.Exists(backupPath)) return null;

            Exception primaryError = null;
            if (File.Exists(path))
            {
                try { return Read(path, accountKey, sessionId); }
                catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is JsonException || exception is ArgumentException)
                {
                    primaryError = exception;
                }
            }

            if (File.Exists(backupPath))
            {
                try
                {
                    var recovered = Read(backupPath, accountKey, sessionId);
                    File.Copy(backupPath, path, true);
                    return recovered;
                }
                catch (Exception exception) when (exception is IOException || exception is JsonException || exception is ArgumentException)
                {
                    throw new InvalidDataException("Session data and its backup are invalid.", new AggregateException(primaryError ?? exception, exception));
                }
            }

            throw new InvalidDataException("Session data is invalid and no backup is available.", primaryError);
        }

        public List<LocalSessionRecord> LoadAll(string accountKey, out string warning)
        {
            var directory = Path.GetDirectoryName(GetPath(accountKey, Guid.Empty));
            var records = new List<LocalSessionRecord>(); warning = null;
            if (!Directory.Exists(directory)) return records;
            var ids = new HashSet<Guid>();
            foreach (var file in Directory.GetFiles(directory, "*.json*"))
            {
                var name = Path.GetFileName(file);
                if (name.EndsWith(".bak", StringComparison.Ordinal)) name = name.Substring(0,name.Length-4);
                if (!name.EndsWith(".json",StringComparison.Ordinal)) continue;
                Guid id; if (!Guid.TryParse(name.Substring(0,name.Length-5),out id) || !ids.Add(id)) continue;
                try { var record = Load(accountKey,id); if(record!=null) records.Add(record); }
                catch (Exception exception) { warning = "Some local records could not be recovered: " + exception.Message; }
            }
            return records;
        }

        private LocalSessionRecord Read(string path, string accountKey, Guid sessionId)
        {
            var record = JsonConvert.DeserializeObject<LocalSessionRecord>(File.ReadAllText(path));
            if (record == null || record.SessionId != sessionId || !string.Equals(record.AccountKey, accountKey, StringComparison.Ordinal))
                throw new InvalidDataException("Session file identity does not match its location.");
            return record;
        }
    }
}
