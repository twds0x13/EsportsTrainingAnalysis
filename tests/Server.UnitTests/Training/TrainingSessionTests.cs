using EsportsTraining.Domain.Training;
using Xunit;

namespace EsportsTraining.Server.UnitTests.Training;

public sealed class TrainingSessionTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Standard_session_without_disconnect_is_globally_eligible_when_completed()
    {
        var session = CreateSession(isStandard: true);
        AppendEvent(session, ConnectivityState.Connected, sequence: 0, elapsedMs: 0);

        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.Equal(SessionLifecycle.Completed, session.Lifecycle);
        Assert.Equal(ResultValidity.Valid, session.ResultValidity);
        Assert.Equal(RankingScope.GlobalEligible, session.RankingScope);
        Assert.Empty(session.InvalidReasonCodes);
        Assert.Equal(SyncStatus.Uploaded, session.SyncStatus);
    }

    [Fact]
    public void Session_with_disconnect_is_local_only()
    {
        var session = CreateSession(isStandard: true);
        AppendEvent(session, ConnectivityState.Connected, sequence: 0, elapsedMs: 0);
        AppendEvent(session, ConnectivityState.Disconnected, sequence: 1, elapsedMs: 30000);
        AppendEvent(session, ConnectivityState.Connected, sequence: 2, elapsedMs: 45000);

        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.Equal(ResultValidity.Valid, session.ResultValidity);
        Assert.Equal(RankingScope.LocalOnly, session.RankingScope);
    }

    [Fact]
    public void Session_completed_while_disconnected_remains_valid_local_only()
    {
        var session = CreateSession(isStandard: true);
        AppendEvent(session, ConnectivityState.Connected, sequence: 0, elapsedMs: 0);
        AppendEvent(session, ConnectivityState.Disconnected, sequence: 1, elapsedMs: 30000);
        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));
        Assert.Equal(ResultValidity.Valid, session.ResultValidity);
        Assert.Equal(RankingScope.LocalOnly, session.RankingScope);
        Assert.True(session.ConnectivityLogComplete);
        Assert.Empty(session.InvalidReasonCodes);
    }

    [Fact]
    public void Custom_configuration_is_local_only()
    {
        var session = CreateSession(isStandard: false);
        AppendEvent(session, ConnectivityState.Connected, sequence: 0, elapsedMs: 0);

        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.Equal(ResultValidity.Valid, session.ResultValidity);
        Assert.Equal(RankingScope.LocalOnly, session.RankingScope);
    }

    [Fact]
    public void Pause_and_incomplete_connectivity_log_are_recorded_as_invalid_reasons()
    {
        var session = CreateSession(isStandard: true);

        session.Complete(
            CreateResult(pauseOccurred: true),
            connectivityLogComplete: false,
            CreatedAt.AddMinutes(2));

        Assert.Equal(ResultValidity.Invalid, session.ResultValidity);
        Assert.Null(session.RankingScope);
        Assert.Equal(
            new[] { InvalidReasonCode.Paused, InvalidReasonCode.ConnectivityLogIncomplete },
            session.InvalidReasonCodes);
    }

    [Fact]
    public void Client_cannot_mark_an_empty_connectivity_log_complete()
    {
        var session = CreateSession(isStandard: true);

        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.Equal(ResultValidity.Invalid, session.ResultValidity);
        Assert.Equal(new[] { InvalidReasonCode.ConnectivityLogIncomplete }, session.InvalidReasonCodes);
        Assert.Null(session.RankingScope);
    }

    [Fact]
    public void Connectivity_log_with_a_sequence_gap_is_invalid()
    {
        var session = CreateSession(isStandard: true);
        AppendEvent(session, ConnectivityState.Connected, sequence: 0, elapsedMs: 0);
        AppendEvent(session, ConnectivityState.Disconnected, sequence: 2, elapsedMs: 30000);

        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.Equal(ResultValidity.Invalid, session.ResultValidity);
        Assert.Equal(new[] { InvalidReasonCode.ConnectivityLogIncomplete }, session.InvalidReasonCodes);
    }

    [Fact]
    public void Connectivity_log_with_non_monotonic_elapsed_time_is_invalid()
    {
        var session = CreateSession(isStandard: true);
        AppendEvent(session, ConnectivityState.Connected, sequence: 0, elapsedMs: 1000);
        AppendEvent(session, ConnectivityState.Disconnected, sequence: 1, elapsedMs: 500);

        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.Equal(ResultValidity.Invalid, session.ResultValidity);
        Assert.Contains(InvalidReasonCode.ConnectivityLogIncomplete, session.InvalidReasonCodes);
    }

    [Fact]
    public void Connectivity_event_replay_is_idempotent_but_conflicting_reuse_is_rejected()
    {
        var session = CreateSession(isStandard: true);
        var eventId = Guid.NewGuid();
        var original = NewEvent(eventId, 0, ConnectivityState.Connected, 0);

        session.AppendConnectivityEvents(new[] { original }, CreatedAt.AddSeconds(1));
        session.AppendConnectivityEvents(new[] { original }, CreatedAt.AddSeconds(2));

        Assert.Single(session.ConnectivityEvents);
        Assert.Throws<InvalidOperationException>(() => session.AppendConnectivityEvents(
            new[] { NewEvent(eventId, 0, ConnectivityState.Disconnected, 0) },
            CreatedAt.AddSeconds(3)));
    }

    [Fact]
    public void Incomplete_connectivity_event_batch_is_rejected_when_ids_or_sequences_repeat()
    {
        var session = CreateSession(isStandard: true);
        var duplicateId = Guid.NewGuid();
        var batch = new[]
        {
            NewEvent(duplicateId, 0, ConnectivityState.Connected, 0),
            NewEvent(duplicateId, 1, ConnectivityState.Disconnected, 10)
        };

        Assert.Throws<InvalidOperationException>(() =>
            session.AppendConnectivityEvents(batch, CreatedAt.AddSeconds(1)));
    }

    [Fact]
    public void In_progress_session_expires_at_thirty_day_boundary()
    {
        var session = CreateSession(isStandard: true);

        Assert.False(session.ExpireIfDue(CreatedAt.AddDays(30).AddTicks(-1)));
        Assert.True(session.ExpireIfDue(CreatedAt.AddDays(30)));
        Assert.Equal(SessionLifecycle.Expired, session.Lifecycle);
        Assert.Throws<InvalidOperationException>(() => session.Complete(
            CreateResult(),
            connectivityLogComplete: true,
            CreatedAt.AddDays(30)));
    }

    [Fact]
    public void Completed_session_does_not_expire()
    {
        var session = CreateSession(isStandard: true);
        session.Complete(CreateResult(), connectivityLogComplete: true, CreatedAt.AddMinutes(2));

        Assert.False(session.ExpireIfDue(CreatedAt.AddDays(31)));
        Assert.Equal(SessionLifecycle.Completed, session.Lifecycle);
    }

    [Fact]
    public void Completion_rejects_result_times_outside_session_boundaries()
    {
        var session = CreateSession(isStandard: true);
        var result = new TrainingResult(
            CreatedAt.AddSeconds(-1),
            CreatedAt.AddSeconds(10),
            new TrainingMetrics(1, 0, 5000),
            pauseOccurred: false);

        Assert.Throws<ArgumentException>(() => session.Complete(
            result,
            connectivityLogComplete: true,
            CreatedAt.AddMinutes(1)));
    }

    [Fact]
    public void Target_count_session_requires_configured_valid_click_count()
    {
        var session = CreateSession(isStandard: true);
        var insufficient = new TrainingResult(
            CreatedAt.AddSeconds(5),
            CreatedAt.AddSeconds(65),
            new TrainingMetrics(19, 2, 50000),
            pauseOccurred: false);

        Assert.Throws<ArgumentException>(() => session.Complete(
            insufficient,
            connectivityLogComplete: true,
            CreatedAt.AddMinutes(2)));
    }

    [Fact]
    public void Invalid_target_count_session_can_be_saved_before_target_is_reached()
    {
        var session = CreateSession(isStandard: true);
        var partial = new TrainingResult(
            CreatedAt.AddSeconds(5),
            CreatedAt.AddSeconds(30),
            new TrainingMetrics(3, 1, 20000),
            pauseOccurred: true);

        session.Complete(partial, connectivityLogComplete: true, CreatedAt.AddMinutes(1));

        Assert.Equal(ResultValidity.Invalid, session.ResultValidity);
        Assert.Contains(InvalidReasonCode.Paused, session.InvalidReasonCodes);
    }

    [Fact]
    public void Configuration_snapshot_must_be_a_json_object()
    {
        Assert.Throws<ArgumentException>(() => TrainingSession.Create(
            Guid.NewGuid(), Guid.Parse("11111111-1111-1111-1111-111111111111"), ExerciseType.FixedTarget,
            EndCondition.TargetCount(20), "v1", "[]", true, CreatedAt));
    }

    private static TrainingSession CreateSession(bool isStandard) => TrainingSession.Create(
        Guid.NewGuid(),
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        ExerciseType.FixedTarget,
        EndCondition.TargetCount(20),
        isStandard ? "fixed-v1" : "custom-v1",
        "{}",
        isStandard,
        CreatedAt);

    private static TrainingResult CreateResult(bool pauseOccurred = false) => new(
        CreatedAt.AddSeconds(5),
        CreatedAt.AddSeconds(65),
        new TrainingMetrics(20, 2, 50000),
        pauseOccurred);

    private static void AppendEvent(
        TrainingSession session,
        ConnectivityState state,
        long sequence,
        long elapsedMs) => session.AppendConnectivityEvents(
        new[] { NewEvent(Guid.NewGuid(), sequence, state, elapsedMs) },
        CreatedAt.AddSeconds(1));

    private static ConnectivityLogEvent NewEvent(
        Guid id,
        long sequence,
        ConnectivityState state,
        long elapsedMs) => new(
        id,
        sequence,
        state,
        elapsedMs,
        CreatedAt.AddMilliseconds(elapsedMs));
}
