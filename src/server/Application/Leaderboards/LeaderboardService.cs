using System.Globalization;
using System.Text.Json;
using EsportsTraining.Domain.Training;

namespace EsportsTraining.Application.Leaderboards;

public sealed class LeaderboardService(ILeaderboardRepository repository)
{
    public async Task<LeaderboardPage> GetAsync(
        string exerciseType, string endConditionType, string configurationVersion,
        string metric, int pageSize, string? cursor, CancellationToken cancellationToken)
    {
        var exercise = ParseName<ExerciseType>(exerciseType);
        var end = ParseName<EndConditionType>(endConditionType);
        var selectedMetric = ParseName<LeaderboardMetric>(metric);
        if (!LeaderboardMetricRules.Supports(selectedMetric, exercise, end))
        {
            throw new ArgumentException("The selected metric is not applicable to this exercise and end condition.");
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationVersion);
        if (configurationVersion.Length > 256 || configurationVersion != configurationVersion.Trim())
        {
            throw new ArgumentException("Configuration version must be at most 256 characters without surrounding whitespace.");
        }
        if (pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be between 1 and 100.");
        }

        LeaderboardPosition? after = null;
        if (cursor is not null)
        {
            try
            {
                if (cursor.Length > 4096)
                {
                    throw new FormatException();
                }
                var decoded = JsonSerializer.Deserialize<Cursor>(Convert.FromBase64String(cursor));
                if (decoded is null || decoded.Version != 1 || decoded.ExerciseType != exerciseType ||
                    decoded.EndConditionType != endConditionType || decoded.ConfigurationVersion != configurationVersion ||
                    decoded.Metric != metric || decoded.Position is null || decoded.Position.SessionId == Guid.Empty ||
                    decoded.Position.SubmittedAtUtc.Offset != TimeSpan.Zero || decoded.Position.SubmittedAtUtc == default ||
                    decoded.Position.Score is null || decoded.Position.Score.Length > 128 ||
                    !decimal.TryParse(decoded.Position.Score, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var score) || score < 0)
                {
                    throw new FormatException();
                }
                after = decoded.Position;
            }
            catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
            {
                throw new ArgumentException("The leaderboard cursor is invalid or belongs to another query.", nameof(cursor));
            }
        }

        var query = new LeaderboardQuery(exercise, end, configurationVersion, selectedMetric, pageSize, after);
        var rows = await repository.GetAsync(query, cancellationToken);
        var items = rows.Take(pageSize).Select(row => row.Entry).ToArray();
        string? nextCursor = null;
        if (rows.Count > pageSize)
        {
            var last = rows[pageSize - 1];
            var position = new LeaderboardPosition(last.ExactScore, last.Entry.ResultSubmittedAtUtc, last.Entry.SessionId);
            nextCursor = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(
                new Cursor(1, exerciseType, endConditionType, configurationVersion, metric, position)));
        }
        return new LeaderboardPage(exerciseType, endConditionType, configurationVersion, metric,
            LeaderboardMetricRules.Descending(selectedMetric) ? "Descending" : "Ascending", items, nextCursor);
    }

    private static T ParseName<T>(string? value) where T : struct, Enum =>
        value is not null && Enum.GetNames<T>().Contains(value, StringComparer.Ordinal)
            ? Enum.Parse<T>(value)
            : throw new ArgumentException($"Unsupported {typeof(T).Name} '{value}'.");

    private sealed record Cursor(int Version, string ExerciseType, string EndConditionType,
        string ConfigurationVersion, string Metric, LeaderboardPosition? Position);
}
