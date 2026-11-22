using EsportsTraining.Domain.Training;
using Xunit;

namespace EsportsTraining.Server.UnitTests.Training;

public sealed class EndConditionTests
{
    [Theory]
    [InlineData(30)]
    [InlineData(300)]
    public void Countdown_accepts_inclusive_bounds(int seconds)
    {
        var condition = EndCondition.Countdown(seconds);

        Assert.Equal(EndConditionType.Countdown, condition.Type);
        Assert.Equal(seconds, condition.Value);
    }

    [Theory]
    [InlineData(29)]
    [InlineData(301)]
    public void Countdown_rejects_values_outside_bounds(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EndCondition.Countdown(seconds));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(1000)]
    public void Target_count_accepts_inclusive_bounds(int targetCount)
    {
        var condition = EndCondition.TargetCount(targetCount);

        Assert.Equal(EndConditionType.TargetCount, condition.Type);
        Assert.Equal(targetCount, condition.Value);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(1001)]
    public void Target_count_rejects_values_outside_bounds(int targetCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EndCondition.TargetCount(targetCount));
    }
}
