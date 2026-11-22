using EsportsTraining.Domain.Training;

namespace EsportsTraining.Application.Training;

public sealed class TrainingConfiguration
{
    public TrainingConfiguration(
        ExerciseType exerciseType,
        string version,
        EndCondition endCondition,
        string snapshotJson)
    {
        ExerciseType = exerciseType;
        Version = version;
        EndCondition = endCondition;
        SnapshotJson = snapshotJson;
    }

    public ExerciseType ExerciseType { get; }

    public string Version { get; }

    public EndCondition EndCondition { get; }

    public string SnapshotJson { get; }
}

public interface ITrainingConfigurationCatalog
{
    IReadOnlyList<TrainingConfiguration> GetPublished();

    TrainingConfiguration? GetPublished(ExerciseType exerciseType, string version);
}
