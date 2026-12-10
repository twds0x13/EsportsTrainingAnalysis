namespace EsportsTraining.Domain.Training;

public sealed class EndCondition
{
    private EndCondition(EndConditionType type, int value)
    {
        Type = type;
        Value = value;
    }

    public EndConditionType Type { get; }

    public int Value { get; }

    public static EndCondition Countdown(int durationSeconds)
    {
        if (durationSeconds is < 30 or > 300)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationSeconds),
                "Countdown duration must be between 30 and 300 seconds.");
        }

        return new EndCondition(EndConditionType.Countdown, durationSeconds);
    }

    public static EndCondition TargetCount(int targetCount)
    {
        if (targetCount is < 20 or > 1000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetCount),
                "Target count must be between 20 and 1000.");
        }

        return new EndCondition(EndConditionType.TargetCount, targetCount);
    }
}
