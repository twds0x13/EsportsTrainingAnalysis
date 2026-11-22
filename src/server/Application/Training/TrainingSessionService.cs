using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EsportsTraining.Domain.Training;

namespace EsportsTraining.Application.Training;

public sealed record CreateTrainingSessionCommand(
    Guid SessionId,
    string ExerciseType,
    string EndConditionType,
    int EndConditionValue,
    string? StandardConfigurationVersion,
    string? CustomConfigurationSnapshotJson);

public sealed record CreateTrainingSessionResult(
    CreateSessionStatus Status,
    SessionHistoryItem Session);

public sealed class TrainingSessionService
{
    private readonly ITrainingConfigurationCatalog _configurationCatalog;
    private readonly ITrainingSessionRepository _sessionRepository;
    private readonly TimeProvider _timeProvider;

    public TrainingSessionService(
        ITrainingConfigurationCatalog configurationCatalog,
        ITrainingSessionRepository sessionRepository,
        TimeProvider timeProvider)
    {
        _configurationCatalog = configurationCatalog;
        _sessionRepository = sessionRepository;
        _timeProvider = timeProvider;
    }

    public IReadOnlyList<TrainingConfiguration> GetPublishedConfigurations() =>
        _configurationCatalog.GetPublished();

    public async Task<CreateTrainingSessionResult?> CreateAsync(
        string ownerId,
        CreateTrainingSessionCommand command,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ExerciseType>(command.ExerciseType, ignoreCase: true, out var exerciseType) ||
            !Enum.IsDefined(exerciseType))
        {
            throw new ArgumentException("Unsupported exercise type.", nameof(command));
        }

        if (!Enum.TryParse<EndConditionType>(command.EndConditionType, ignoreCase: true, out var endConditionType) ||
            !Enum.IsDefined(endConditionType))
        {
            throw new ArgumentException("Unsupported end condition type.", nameof(command));
        }

        var requestedEndCondition = endConditionType switch
        {
            EndConditionType.Countdown => EndCondition.Countdown(command.EndConditionValue),
            EndConditionType.TargetCount => EndCondition.TargetCount(command.EndConditionValue),
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };

        TrainingConfiguration? configuration = null;
        var referencesPublishedConfiguration = !string.IsNullOrWhiteSpace(command.StandardConfigurationVersion);
        string configurationVersion;
        string snapshotJson;
        EndCondition effectiveEndCondition;
        var isStandard = false;

        if (referencesPublishedConfiguration)
        {
            configuration = _configurationCatalog.GetPublished(
                exerciseType,
                command.StandardConfigurationVersion!);
            if (configuration is null)
            {
                return null;
            }

            configurationVersion = configuration.Version;
            snapshotJson = string.IsNullOrWhiteSpace(command.CustomConfigurationSnapshotJson)
                ? configuration.SnapshotJson
                : command.CustomConfigurationSnapshotJson;
            effectiveEndCondition = requestedEndCondition;
            isStandard = configuration.EndCondition.Type == requestedEndCondition.Type &&
                configuration.EndCondition.Value == requestedEndCondition.Value &&
                string.Equals(
                    CanonicalizeJson(configuration.SnapshotJson),
                    CanonicalizeJson(snapshotJson),
                    StringComparison.Ordinal);
        }
        else
        {
            configurationVersion = "custom";
            snapshotJson = string.IsNullOrWhiteSpace(command.CustomConfigurationSnapshotJson)
                ? "{}"
                : command.CustomConfigurationSnapshotJson;
            effectiveEndCondition = requestedEndCondition;
        }

        var now = _timeProvider.GetUtcNow();
        var session = TrainingSession.Create(
            command.SessionId,
            ownerId,
            exerciseType,
            effectiveEndCondition,
            configurationVersion,
            snapshotJson,
            isStandard,
            now);
        var fingerprint = Fingerprint(
            command.SessionId,
            ownerId,
            exerciseType,
            effectiveEndCondition,
            configurationVersion,
            CanonicalizeJson(snapshotJson));

        var outcome = await _sessionRepository.CreateAsync(
            session,
            fingerprint,
            cancellationToken);

        return new CreateTrainingSessionResult(outcome.Status, outcome.Session);
    }

    public Task<AppendConnectivityOutcome> AppendConnectivityEventsAsync(
        Guid sessionId,
        string ownerId,
        IReadOnlyList<ConnectivityLogEvent> events,
        CancellationToken cancellationToken) =>
        _sessionRepository.AppendConnectivityEventsAsync(
            sessionId,
            ownerId,
            events,
            _timeProvider.GetUtcNow(),
            cancellationToken);

    public Task<CompleteSessionOutcome> CompleteAsync(
        Guid sessionId,
        string ownerId,
        TrainingResult result,
        bool connectivityLogComplete,
        string requestFingerprint,
        CancellationToken cancellationToken) =>
        _sessionRepository.CompleteAsync(
            sessionId,
            ownerId,
            result,
            connectivityLogComplete,
            requestFingerprint,
            _timeProvider.GetUtcNow(),
            cancellationToken);

    public static string ComputeResultFingerprint(
        Guid sessionId,
        string ownerId,
        TrainingResult result,
        bool connectivityLogComplete)
    {
        var metricsJson = CanonicalizeJson(JsonSerializer.Serialize(result.Metrics.ExerciseMetrics));
        var canonical = string.Join(
            "\n",
            sessionId.ToString("D"),
            ownerId,
            result.StartedAtUtc.ToString("O"),
            result.EndedAtUtc.ToString("O"),
            result.Metrics.ActiveDurationMs.ToString(System.Globalization.CultureInfo.InvariantCulture),
            result.Metrics.ValidClickCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            result.Metrics.InvalidClickCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            result.PauseOccurred,
            connectivityLogComplete,
            metricsJson);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string Fingerprint(
        Guid sessionId,
        string ownerId,
        ExerciseType exerciseType,
        EndCondition endCondition,
        string configurationVersion,
        string snapshotJson)
    {
        var canonical = string.Join(
            "\n",
            sessionId.ToString("D"),
            ownerId,
            exerciseType.ToString(),
            endCondition.Type.ToString(),
            endCondition.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            configurationVersion,
            snapshotJson);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string CanonicalizeJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCanonical(document.RootElement, writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(JsonElement element, Utf8JsonWriter writer)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(property.Value, writer);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonical(item, writer);
                }
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
