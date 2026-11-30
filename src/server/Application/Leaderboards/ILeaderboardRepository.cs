using EsportsTraining.Domain.Training;

namespace EsportsTraining.Application.Leaderboards;

public sealed record LeaderboardPosition(string Score, DateTimeOffset SubmittedAtUtc, Guid SessionId);

public sealed record LeaderboardQuery(
    ExerciseType ExerciseType,
    EndConditionType EndConditionType,
    string ConfigurationVersion,
    LeaderboardMetric Metric,
    int PageSize,
    LeaderboardPosition? After);

public sealed record LeaderboardEntry(
    long Rank,
    string Nickname,
    decimal Score,
    Guid SessionId,
    int EndConditionValue,
    DateTimeOffset ResultSubmittedAtUtc);

public sealed record LeaderboardRow(LeaderboardEntry Entry, string ExactScore);

public interface ILeaderboardRepository
{
    Task<IReadOnlyList<LeaderboardRow>> GetAsync(LeaderboardQuery query, CancellationToken cancellationToken);
}

public sealed record LeaderboardPage(
    string ExerciseType,
    string EndConditionType,
    string ConfigurationVersion,
    string Metric,
    string SortDirection,
    IReadOnlyList<LeaderboardEntry> Items,
    string? NextCursor);
