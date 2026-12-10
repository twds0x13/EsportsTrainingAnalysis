namespace EsportsTraining.Domain.Training;

public sealed class ConnectivityLogEvent
{
    public ConnectivityLogEvent(
        Guid eventId,
        long sequence,
        ConnectivityState state,
        long elapsedSinceSessionStartMs,
        DateTimeOffset observedAtUtc)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("Event ID must not be empty.", nameof(eventId));
        }

        if (sequence < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence));
        }

        if (elapsedSinceSessionStartMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsedSinceSessionStartMs));
        }

        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        EventId = eventId;
        Sequence = sequence;
        State = state;
        ElapsedSinceSessionStartMs = elapsedSinceSessionStartMs;
        var utc = observedAtUtc.ToUniversalTime();
        ObservedAtUtc = utc.AddTicks(-(utc.Ticks % 10));
    }

    public Guid EventId { get; }

    public long Sequence { get; }

    public ConnectivityState State { get; }

    public long ElapsedSinceSessionStartMs { get; }

    public DateTimeOffset ObservedAtUtc { get; }
}
