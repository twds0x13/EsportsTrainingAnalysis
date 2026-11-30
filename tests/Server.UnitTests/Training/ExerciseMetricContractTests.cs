using EsportsTraining.Domain.Training;
using Xunit;

namespace EsportsTraining.Server.UnitTests.Training;

public sealed class ExerciseMetricContractTests
{
    [Fact]
    public void Missing_metrics_and_extension_fields_are_supported()
    {
        foreach (var exercise in Enum.GetValues<ExerciseType>())
        {
            ExerciseMetricContract.Validate(exercise, new TrainingMetrics(0, 0, 0));
            ExerciseMetricContract.Validate(exercise, Metrics(("futureMetric", -1)));
        }
    }

    [Theory]
    [InlineData(ExerciseType.FixedTarget, "averageClickIntervalMs", 150)]
    [InlineData(ExerciseType.MovingTarget, "crosshairCoverageRate", 0)]
    [InlineData(ExerciseType.MovingTarget, "crosshairCoverageRate", 1)]
    public void Applicable_values_are_accepted(ExerciseType exercise, string name, decimal value) =>
        ExerciseMetricContract.Validate(exercise, Metrics((name, value)));

    [Theory]
    [InlineData(ExerciseType.FixedTarget, "averageClickIntervalMs", -1)]
    [InlineData(ExerciseType.MovingTarget, "crosshairCoverageRate", -1)]
    [InlineData(ExerciseType.MovingTarget, "crosshairCoverageRate", 1.01)]
    [InlineData(ExerciseType.FixedTarget, "crosshairCoverageRate", 0.5)]
    [InlineData(ExerciseType.MovingTarget, "averageClickIntervalMs", 5)]
    [InlineData(ExerciseType.FixedTarget, "averageReactionTimeMs", 50)]
    public void Invalid_values_or_wrong_exercises_are_rejected(ExerciseType exercise, string name, decimal value) =>
        Assert.Throws<ArgumentException>(() => ExerciseMetricContract.Validate(exercise, Metrics((name, value))));

    [Fact]
    public void Reaction_metrics_are_a_pair_and_fastest_cannot_exceed_average()
    {
        ExerciseMetricContract.Validate(ExerciseType.ReactionTarget,
            Metrics(("averageReactionTimeMs", 240), ("fastestReactionTimeMs", 150)));
        Assert.Throws<ArgumentException>(() => ExerciseMetricContract.Validate(ExerciseType.ReactionTarget,
            Metrics(("averageReactionTimeMs", 240))));
        Assert.Throws<ArgumentException>(() => ExerciseMetricContract.Validate(ExerciseType.ReactionTarget,
            Metrics(("fastestReactionTimeMs", 150))));
        Assert.Throws<ArgumentException>(() => ExerciseMetricContract.Validate(ExerciseType.ReactionTarget,
            Metrics(("averageReactionTimeMs", 240), ("fastestReactionTimeMs", 250))));
    }

    [Fact]
    public void Missing_observations_cannot_be_replaced_with_fake_zero_times()
    {
        Assert.Throws<ArgumentException>(() => ExerciseMetricContract.Validate(ExerciseType.FixedTarget,
            new TrainingMetrics(1, 0, 100, new Dictionary<string, decimal> { ["averageClickIntervalMs"] = 0 })));
        Assert.Throws<ArgumentException>(() => ExerciseMetricContract.Validate(ExerciseType.ReactionTarget,
            new TrainingMetrics(0, 0, 100, new Dictionary<string, decimal>
            {
                ["averageReactionTimeMs"] = 0, ["fastestReactionTimeMs"] = 0
            })));
    }

    [Fact]
    public void Metrics_snapshot_cannot_be_changed_after_validation_and_count_sum_cannot_overflow()
    {
        var input = new Dictionary<string, decimal> { ["averageClickIntervalMs"] = 150 };
        var metrics = new TrainingMetrics(20, 0, 1000, input);
        input["averageClickIntervalMs"] = -1;
        Assert.Equal(150, metrics.ExerciseMetrics["averageClickIntervalMs"]);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, decimal>)metrics.ExerciseMetrics)["averageClickIntervalMs"] = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new TrainingMetrics(long.MaxValue, 1, 1));
        Assert.Equal(long.MaxValue, new TrainingMetrics(long.MaxValue, 0, 1).TotalClickCount);
    }

    [Fact]
    public void Completing_a_session_validates_metrics_before_saving_a_result()
    {
        var created = DateTimeOffset.UtcNow;
        var session = TrainingSession.Create(Guid.NewGuid(), Guid.NewGuid(), ExerciseType.MovingTarget,
            EndCondition.Countdown(60), "v1", "{}", true, created);
        var result = new TrainingResult(created, created.AddSeconds(60), Metrics(("crosshairCoverageRate", 2)), false);
        Assert.Throws<ArgumentException>(() => session.Complete(result, true, created.AddSeconds(61)));
        Assert.Equal(SessionLifecycle.InProgress, session.Lifecycle);
        Assert.Null(session.Metrics);
    }

    private static TrainingMetrics Metrics(params (string Key, decimal Value)[] values) =>
        new(20, 0, 1000, values.ToDictionary(item => item.Key, item => item.Value));
}
