using EsportsTraining.Domain.Training;
using Xunit;

namespace EsportsTraining.Server.UnitTests.Training;

public sealed class TrainingMetricsTests
{
    [Fact]
    public void Rates_use_clicks_per_minute_and_accuracy_is_zero_without_clicks()
    {
        var metrics = new TrainingMetrics(
            validClickCount: 8,
            invalidClickCount: 2,
            activeDurationMs: 30000);

        Assert.Equal(20m, metrics.AllClicksPerMinute);
        Assert.Equal(16m, metrics.ValidClicksPerMinute);
        Assert.Equal(0.8m, metrics.ValidClickRate);
        Assert.Equal(10, metrics.TotalClickCount);

        var empty = new TrainingMetrics(0, 0, 1000);
        Assert.Equal(0m, empty.ValidClickRate);
    }

    [Fact]
    public void Rates_are_zero_when_active_duration_is_zero()
    {
        var metrics = new TrainingMetrics(
            validClickCount: 5,
            invalidClickCount: 3,
            activeDurationMs: 0);

        Assert.Equal(0m, metrics.AllClicksPerMinute);
        Assert.Equal(0m, metrics.ValidClicksPerMinute);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    public void Rejects_negative_counts_or_duration(long valid, long invalid, long duration)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TrainingMetrics(valid, invalid, duration));
    }
}
