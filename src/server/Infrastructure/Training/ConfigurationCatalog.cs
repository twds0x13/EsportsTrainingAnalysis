using System.Text.Json;
using System.Text.Json.Serialization;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Training;

namespace EsportsTraining.Infrastructure.Training;

public sealed class ConfigurationCatalog : ITrainingConfigurationCatalog
{
    private readonly IReadOnlyList<TrainingConfiguration> _configurations;

    public ConfigurationCatalog(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new InvalidOperationException($"Training configuration directory '{directory}' does not exist.");
        }

        var files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        if (files.Length == 0)
        {
            throw new InvalidOperationException($"Training configuration directory '{directory}' contains no JSON files.");
        }

        var configurations = new List<TrainingConfiguration>();
        var identities = new HashSet<(ExerciseType ExerciseType, string Version)>();
        foreach (var file in files)
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                RejectDuplicateProperties(document.RootElement);
                var catalog = document.RootElement.Deserialize<CatalogFile>(SerializerOptions)
                    ?? throw new InvalidOperationException("The catalog must be an object.");
                if (catalog.SchemaVersion != 1)
                {
                    throw new InvalidOperationException("Only catalog schemaVersion 1 is supported.");
                }
                if (catalog.Configurations is null)
                {
                    throw new InvalidOperationException("The configurations field must be an array.");
                }

                foreach (var entry in catalog.Configurations)
                {
                    if (entry is null)
                    {
                        throw new InvalidOperationException("A configuration must be an object.");
                    }
                    var exerciseType = ParseName<ExerciseType>(entry.ExerciseType);
                    var endType = ParseName<EndConditionType>(entry.EndConditionType);
                    if (string.IsNullOrWhiteSpace(entry.Version) || entry.Version != entry.Version.Trim())
                    {
                        throw new InvalidOperationException("A version must be nonempty without leading or trailing whitespace.");
                    }
                    if (!identities.Add((exerciseType, entry.Version)))
                    {
                        throw new InvalidOperationException($"Duplicate configuration version '{exerciseType}/{entry.Version}'.");
                    }
                    if (entry.Snapshot.ValueKind != JsonValueKind.Object)
                    {
                        throw new InvalidOperationException("A configuration snapshot must be a JSON object.");
                    }
                    var endCondition = endType switch
                    {
                        EndConditionType.Countdown => EndCondition.Countdown(entry.Value),
                        EndConditionType.TargetCount => EndCondition.TargetCount(entry.Value),
                        _ => throw new InvalidOperationException("Unsupported end condition.")
                    };
                    configurations.Add(new TrainingConfiguration(
                        exerciseType, entry.Version, endCondition, entry.Snapshot.GetRawText()));
                }
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException
                or ArgumentException or InvalidOperationException)
            {
                throw new InvalidOperationException($"Invalid training configuration file '{file}': {exception.Message}", exception);
            }
        }
        _configurations = configurations.AsReadOnly();
    }

    public IReadOnlyList<TrainingConfiguration> GetPublished() => _configurations;

    public TrainingConfiguration? GetPublished(ExerciseType exerciseType, string version) =>
        _configurations.FirstOrDefault(item => item.ExerciseType == exerciseType &&
            string.Equals(item.Version, version, StringComparison.Ordinal));

    private static T ParseName<T>(string? value) where T : struct, Enum =>
        value is not null && Enum.GetNames<T>().Contains(value, StringComparer.Ordinal)
            ? Enum.Parse<T>(value)
            : throw new InvalidOperationException($"Unsupported {typeof(T).Name} '{value}'.");

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new InvalidOperationException($"Duplicate JSON property '{property.Name}'.");
                }
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RejectDuplicateProperties(item);
            }
        }
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed class CatalogFile
    {
        public required int SchemaVersion { get; init; }
        public required ConfigurationEntry?[]? Configurations { get; init; }
    }

    private sealed class ConfigurationEntry
    {
        public required string? ExerciseType { get; init; }
        public required string? Version { get; init; }
        public required string? EndConditionType { get; init; }
        public required int Value { get; init; }
        public required JsonElement Snapshot { get; init; }
    }
}
