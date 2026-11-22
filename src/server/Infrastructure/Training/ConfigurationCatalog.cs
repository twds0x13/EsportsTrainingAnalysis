using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Training;
using Microsoft.Extensions.Configuration;
using System.Text.Json;

namespace EsportsTraining.Infrastructure.Training;

public sealed class ConfigurationCatalog : ITrainingConfigurationCatalog
{
    private readonly IReadOnlyList<TrainingConfiguration> _configurations;

    public ConfigurationCatalog(IConfiguration configuration)
    {
        var published = new List<TrainingConfiguration>();
        foreach (var exerciseSection in configuration.GetSection("TrainingConfigurations").GetChildren())
        {
            if (!Enum.TryParse<ExerciseType>(exerciseSection.Key, ignoreCase: true, out var exerciseType) ||
                !Enum.IsDefined(exerciseType))
            {
                throw new InvalidOperationException(
                    $"Unsupported training exercise configuration '{exerciseSection.Key}'.");
            }

            foreach (var endConditionSection in exerciseSection.GetChildren())
            {
                if (!Enum.TryParse<EndConditionType>(endConditionSection.Key, ignoreCase: true, out var endType) ||
                    !Enum.IsDefined(endType))
                {
                    throw new InvalidOperationException(
                        $"Unsupported end condition '{endConditionSection.Key}' for '{exerciseSection.Key}'.");
                }

                var version = endConditionSection["Version"];
                var snapshot = endConditionSection["SnapshotJson"];
                var valueText = endConditionSection["Value"];
                if (string.IsNullOrWhiteSpace(version) ||
                    string.IsNullOrWhiteSpace(snapshot) ||
                    !int.TryParse(valueText, out var value))
                {
                    throw new InvalidOperationException(
                        $"Configuration '{exerciseSection.Key}/{endConditionSection.Key}' requires Version, Value, and SnapshotJson.");
                }

                try
                {
                    using var document = JsonDocument.Parse(snapshot);
                    if (document.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        throw new InvalidOperationException(
                            $"Configuration snapshot '{exerciseSection.Key}/{endConditionSection.Key}' must be a JSON object.");
                    }
                }
                catch (JsonException exception)
                {
                    throw new InvalidOperationException(
                        $"Configuration snapshot '{exerciseSection.Key}/{endConditionSection.Key}' is not valid JSON.",
                        exception);
                }

                var endCondition = endType switch
                {
                    EndConditionType.Countdown => EndCondition.Countdown(value),
                    EndConditionType.TargetCount => EndCondition.TargetCount(value),
                    _ => throw new InvalidOperationException("Unsupported end condition.")
                };
                published.Add(new TrainingConfiguration(exerciseType, version, endCondition, snapshot));
            }
        }

        var duplicates = published
            .GroupBy(item => (item.ExerciseType, item.EndCondition.Type))
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicates is not null)
        {
            throw new InvalidOperationException(
                $"Only one active standard version is allowed per exercise and end condition: {duplicates.Key}.");
        }

        _configurations = published.AsReadOnly();
    }

    public IReadOnlyList<TrainingConfiguration> GetPublished() => _configurations;

    public TrainingConfiguration? GetPublished(ExerciseType exerciseType, string version) =>
        _configurations.FirstOrDefault(item =>
            item.ExerciseType == exerciseType &&
            string.Equals(item.Version, version, StringComparison.Ordinal));
}
