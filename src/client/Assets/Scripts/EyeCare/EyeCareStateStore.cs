using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace EsportsTraining.Client.EyeCare
{
    public sealed class EyeCareStateStore
    {
        private readonly string _rootDirectory;
        public EyeCareStateStore(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("Root directory is required.", nameof(rootDirectory));
            _rootDirectory = rootDirectory;
        }

        public string GetPath(string accountKey, string apiBaseUrl)
        {
            if (string.IsNullOrWhiteSpace(accountKey) || accountKey.Length != 64) throw new ArgumentException("Account key is invalid.", nameof(accountKey));
            if (string.IsNullOrWhiteSpace(apiBaseUrl)) throw new ArgumentException("API base URL is required.", nameof(apiBaseUrl));
            using (var sha = SHA256.Create())
            {
                var digest = sha.ComputeHash(Encoding.UTF8.GetBytes(apiBaseUrl.TrimEnd('/').ToLowerInvariant()));
                var serverKey = BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
                return Path.Combine(_rootDirectory, accountKey, "eye-care", serverKey + ".json");
            }
        }

        public EyeCareLocalState Load(string accountKey, string apiBaseUrl)
        {
            var path = GetPath(accountKey, apiBaseUrl);
            var backup = path + ".bak";
            if (!File.Exists(path) && !File.Exists(backup)) return new EyeCareLocalState();
            Exception primary = null;
            if (File.Exists(path))
            {
                try { return Read(path); }
                catch (Exception e) when (e is IOException || e is JsonException || e is InvalidOperationException || e is ArgumentException) { primary = e; }
            }
            if (File.Exists(backup))
            {
                try
                {
                    var state = Read(backup);
                    File.Copy(backup, path, true);
                    return state;
                }
                catch (Exception e) when (e is IOException || e is JsonException || e is InvalidOperationException || e is ArgumentException)
                { throw new InvalidDataException("Eye-care state and backup are invalid.", new AggregateException(primary ?? e, e)); }
            }
            throw new InvalidDataException("Eye-care state is invalid and no backup is available.", primary);
        }

        public void Save(string accountKey, string apiBaseUrl, EyeCareLocalState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.Validate();
            var path = GetPath(accountKey, apiBaseUrl);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonConvert.SerializeObject(state, Formatting.Indented));
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", true);
            else File.Move(temporary, path);
        }

        private static EyeCareLocalState Read(string path)
        {
            var state = JsonConvert.DeserializeObject<EyeCareLocalState>(File.ReadAllText(path));
            if (state == null) throw new InvalidDataException("Eye-care state file is empty.");
            state.Validate();
            return state;
        }
    }
}
