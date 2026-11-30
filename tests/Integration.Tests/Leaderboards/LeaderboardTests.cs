using System.Text;
using System.Text.Json;
using EsportsTraining.Api.Controllers;
using EsportsTraining.Application.Leaderboards;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Accounts;
using EsportsTraining.Domain.Training;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Infrastructure.Leaderboards;
using EsportsTraining.Infrastructure.Training;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EsportsTraining.Integration.Tests.Leaderboards;

public sealed class LeaderboardTests
{
    [Fact]
    public async Task Competition_ranks_and_tied_result_order_survive_page_boundaries()
    {
        await using var fixture = await Fixture.CreateAsync();
        var laterTie = await fixture.AddAsync(valid: 30, submittedOffset: 2);
        var earlierTie = await fixture.AddAsync(valid: 30, submittedOffset: 1);
        var third = await fixture.AddAsync(valid: 20, submittedOffset: 3);
        var firstPage = await fixture.GetAsync(pageSize: 1);
        var first = Assert.Single(firstPage.Items);
        Assert.Equal(earlierTie, first.SessionId);
        Assert.Equal(1, first.Rank);
        Assert.NotNull(firstPage.NextCursor);
        var secondPage = await fixture.GetAsync(pageSize: 1, cursor: firstPage.NextCursor);
        Assert.Equal(laterTie, Assert.Single(secondPage.Items).SessionId);
        Assert.Equal(1, secondPage.Items[0].Rank);
        var thirdPage = await fixture.GetAsync(pageSize: 1, cursor: secondPage.NextCursor);
        Assert.Equal(third, Assert.Single(thirdPage.Items).SessionId);
        Assert.Equal(3, thirdPage.Items[0].Rank);
        Assert.Null(thirdPage.NextCursor);
        // Equal scores and equal receipt timestamps still have a deterministic UUID order.
        await fixture.AddAsync(valid: 40, submittedOffset: 0);
        await fixture.AddAsync(valid: 40, submittedOffset: 0);
        var tied = await fixture.GetAsync();
        Assert.Equal(tied.Items.Take(2).Select(item => item.SessionId).Order(), tied.Items.Take(2).Select(item => item.SessionId));
        Assert.Equal(new long[] { 1, 1, 3, 3, 5 }, tied.Items.Select(item => item.Rank));
        var tiedFirst = await fixture.GetAsync(pageSize: 1);
        var tiedNext = await fixture.GetAsync(pageSize: 1, cursor: tiedFirst.NextCursor);
        Assert.Equal(tied.Items[1].SessionId, Assert.Single(tiedNext.Items).SessionId);
        Assert.Equal(1, tiedNext.Items[0].Rank);
    }

    [Fact]
    public async Task Eligibility_excludes_local_invalid_unfinished_and_other_configuration_groups()
    {
        await using var fixture = await Fixture.CreateAsync();
        var included = await fixture.AddAsync();
        await fixture.AddAsync(isStandard: false);
        await fixture.AddAsync(disconnected: true);
        await fixture.AddAsync(paused: true);
        await fixture.AddAsync(logComplete: false);
        await fixture.AddAsync(complete: false);
        await fixture.AddAsync(version: "v2");
        await fixture.AddAsync(exercise: ExerciseType.MovingTarget);
        await fixture.AddAsync(end: EndConditionType.TargetCount);
        var page = await fixture.GetAsync();
        Assert.Equal(included, Assert.Single(page.Items).SessionId);
        Assert.Empty((await fixture.GetAsync(version: "missing")).Items);
        await fixture.Database.ExecuteAsync("UPDATE accounts SET nickname = '改过的昵称';");
        var renamed = Assert.Single((await fixture.GetAsync()).Items);
        Assert.Equal("改过的昵称", renamed.Nickname);
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(page));
        var publicEntry = payload.RootElement.GetProperty("Items")[0];
        Assert.False(publicEntry.TryGetProperty("AccountId", out _));
        Assert.False(publicEntry.TryGetProperty("OwnerId", out _));
        Assert.False(publicEntry.TryGetProperty("Subject", out _));
    }

    [Fact]
    public async Task Duration_board_is_ascending_and_versions_remain_separate()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.AddAsync(end: EndConditionType.TargetCount, duration: 60000);
        var fastest = await fixture.AddAsync(end: EndConditionType.TargetCount, duration: 10000);
        await fixture.AddAsync(end: EndConditionType.TargetCount, duration: 1000, version: "v2");
        var page = await fixture.GetAsync(metric: "ActiveDurationMs", end: "TargetCount", pageSize: 1);
        Assert.Equal("Ascending", page.SortDirection);
        Assert.Equal(fastest, Assert.Single(page.Items).SessionId);
        var next = await fixture.GetAsync(metric: "ActiveDurationMs", end: "TargetCount", pageSize: 1, cursor: page.NextCursor);
        Assert.Equal(2, Assert.Single(next.Items).Rank);
        Assert.Equal(60000, next.Items[0].Score);
    }

    [Theory]
    [InlineData("AllClicksPerMinute", 25)]
    [InlineData("ValidClicksPerMinute", 20)]
    [InlineData("ValidClickRate", 0.8)]
    public async Task Common_rates_use_server_formulas(string metric, decimal expected)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.AddAsync(valid: 20, invalid: 5, duration: 60000);
        Assert.Equal(expected, Assert.Single((await fixture.GetAsync(metric: metric)).Items).Score);
    }

    [Fact]
    public async Task Zero_denominators_and_large_counts_are_finite_and_cursor_keeps_exact_fraction()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.AddAsync(valid: 0, invalid: 0, duration: 0);
        Assert.Equal(0, Assert.Single((await fixture.GetAsync(metric: "AllClicksPerMinute")).Items).Score);
        await fixture.AddAsync(valid: long.MaxValue, duration: 1);
        var large = await fixture.GetAsync(metric: "AllClicksPerMinute");
        Assert.Equal(long.MaxValue * 60000m, large.Items[0].Score);
        Assert.Equal(0, large.Items[1].Score);
        await fixture.AddAsync(valid: 1, invalid: 2);
        await fixture.AddAsync(valid: 2, invalid: 4);
        var first = await fixture.GetAsync(metric: "ValidClickRate", pageSize: 2);
        Assert.NotNull(first.NextCursor);
        var second = await fixture.GetAsync(metric: "ValidClickRate", pageSize: 2, cursor: first.NextCursor);
        Assert.Equal(2, second.Items[0].Rank);
        Assert.NotEqual(first.Items[1].SessionId, second.Items[0].SessionId);
        Assert.Equal(first.Items[1].Score, second.Items[0].Score);
    }

    [Theory]
    [InlineData("FixedTarget", "AverageClickIntervalMs", "averageClickIntervalMs", 150, "Ascending")]
    [InlineData("MovingTarget", "CrosshairCoverageRate", "crosshairCoverageRate", 0.75, "Descending")]
    [InlineData("ReactionTarget", "AverageReactionTimeMs", "averageReactionTimeMs", 240, "Ascending")]
    [InlineData("ReactionTarget", "FastestReactionTimeMs", "fastestReactionTimeMs", 150, "Ascending")]
    public async Task Exercise_specific_boards_exclude_missing_values_and_sort_in_the_right_direction(
        string exercise, string metric, string field, decimal value, string direction)
    {
        await using var fixture = await Fixture.CreateAsync();
        var type = Enum.Parse<ExerciseType>(exercise);
        await fixture.AddAsync(exercise: type);
        var metrics = new Dictionary<string, decimal> { [field] = value };
        if (type == ExerciseType.ReactionTarget)
        {
            metrics["averageReactionTimeMs"] = 240;
            metrics["fastestReactionTimeMs"] = 150;
        }
        var included = await fixture.AddAsync(exercise: type, metrics: metrics);
        var page = await fixture.GetAsync(exercise: exercise, metric: metric);
        Assert.Equal(direction, page.SortDirection);
        Assert.Equal(included, Assert.Single(page.Items).SessionId);
        Assert.Equal(value, page.Items[0].Score);
    }

    [Fact]
    public async Task Invalid_metrics_rollback_result_and_can_be_corrected_and_retried()
    {
        await using var fixture = await Fixture.CreateAsync();
        var id = await fixture.AddAsync(exercise: ExerciseType.MovingTarget, complete: false);
        var repository = new PostgreSqlTrainingSessionRepository(fixture.Database.DataSource);
        var invalid = new TrainingResult(Fixture.Created, Fixture.Created.AddSeconds(60),
            new TrainingMetrics(20, 0, 60000, new Dictionary<string, decimal> { ["crosshairCoverageRate"] = 2 }), false);
        await Assert.ThrowsAsync<ArgumentException>(() => repository.CompleteAsync(id, fixture.OwnerId, invalid, true,
            "invalid", Fixture.Created.AddMinutes(2), CancellationToken.None));
        await using (var command = fixture.Database.DataSource.CreateCommand("SELECT count(*) FROM training_sessions WHERE lifecycle = 2;"))
        {
            Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
        var corrected = new TrainingResult(Fixture.Created, Fixture.Created.AddSeconds(60),
            new TrainingMetrics(20, 0, 60000, new Dictionary<string, decimal> { ["crosshairCoverageRate"] = 0.75m }), false);
        var completed = await repository.CompleteAsync(id, fixture.OwnerId, corrected, true, "corrected",
            Fixture.Created.AddMinutes(2), CancellationToken.None);
        Assert.Equal(CompleteSessionStatus.Completed, completed.Status);
        Assert.Equal(0.75m, Assert.Single((await fixture.GetAsync(exercise: "MovingTarget", metric: "CrosshairCoverageRate")).Items).Score);
    }

    [Theory]
    [InlineData("FixedTarget", "Countdown", "v1", "AverageReactionTimeMs", 50, null)]
    [InlineData("FixedTarget", "Countdown", "v1", "ActiveDurationMs", 50, null)]
    [InlineData("FixedTarget", "TargetCount", "v1", "TargetCount", 50, null)]
    [InlineData("1", "Countdown", "v1", "TargetCount", 50, null)]
    [InlineData("FixedTarget", "Countdown", "v1", "TargetCount; DROP TABLE accounts", 50, null)]
    [InlineData("FixedTarget", "Countdown", "", "TargetCount", 50, null)]
    [InlineData("FixedTarget", "Countdown", "v1", "TargetCount", 0, null)]
    [InlineData("FixedTarget", "Countdown", "v1", "TargetCount", 101, null)]
    [InlineData("FixedTarget", "Countdown", "v1", "TargetCount", 50, "bad cursor")]
    public async Task Invalid_queries_return_400(string exercise, string end, string version, string metric, int pageSize, string? cursor)
    {
        await using var fixture = await Fixture.CreateAsync();
        using var services = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        var controller = new LeaderboardController(fixture.Service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } }
        };
        var result = await controller.Get(exercise, end, version, metric, cursor, pageSize, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task Cursor_cannot_be_reused_for_another_query_and_configuration_names_are_parameterized()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.AddAsync();
        await fixture.AddAsync();
        var page = await fixture.GetAsync(pageSize: 1);
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.GetAsync(metric: "ValidClickRate", cursor: page.NextCursor));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.GetAsync(version: "v2", cursor: page.NextCursor));
        Assert.Empty((await fixture.GetAsync(version: "v1' OR TRUE --")).Items);
        var malformed = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"Version\":1,\"Position\":null}"));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.GetAsync(cursor: malformed));
        Assert.Equal(1, await fixture.Database.CountAsync("accounts"));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public static readonly DateTimeOffset Created = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private Fixture(PostgreSqlTestDatabase database, Guid ownerId)
        {
            Database = database;
            OwnerId = ownerId;
            Service = new LeaderboardService(new PostgreSqlLeaderboardRepository(database.DataSource));
        }
        public PostgreSqlTestDatabase Database { get; }
        public Guid OwnerId { get; }
        public LeaderboardService Service { get; }
        public static async Task<Fixture> CreateAsync()
        {
            var database = await PostgreSqlTestDatabase.CreateAsync();
            var profile = await new PostgreSqlAccountRepository(database.DataSource).ResolveAsync(
                new ExternalIdentity("leaderboard-test", "user"), CancellationToken.None);
            return new Fixture(database, profile.AccountId);
        }

        public async Task<Guid> AddAsync(long valid = 20, long invalid = 0, long duration = 60000,
            ExerciseType exercise = ExerciseType.FixedTarget, EndConditionType end = EndConditionType.Countdown,
            string version = "v1", bool isStandard = true, bool disconnected = false, bool paused = false,
            bool logComplete = true, bool complete = true, int submittedOffset = 0, Dictionary<string, decimal>? metrics = null)
        {
            var repository = new PostgreSqlTrainingSessionRepository(Database.DataSource);
            var condition = end == EndConditionType.Countdown ? EndCondition.Countdown(60) : EndCondition.TargetCount(20);
            var session = TrainingSession.Create(Guid.NewGuid(), OwnerId, exercise, condition, version, "{}", isStandard, Created);
            await repository.CreateAsync(session, TrainingSessionService.ComputeCreateFingerprint(session), CancellationToken.None);
            var connected = new ConnectivityLogEvent(Guid.NewGuid(), 0, ConnectivityState.Connected, 0, Created);
            var events = new List<ConnectivityLogEvent> { connected };
            if (disconnected)
            {
                events.Add(new ConnectivityLogEvent(Guid.NewGuid(), 1, ConnectivityState.Disconnected, 30000, Created.AddSeconds(30)));
            }
            await repository.AppendConnectivityEventsAsync(session.Id, OwnerId, events, Created.AddMinutes(1), CancellationToken.None);
            if (complete)
            {
                var result = new TrainingResult(Created, Created.AddSeconds(60), new TrainingMetrics(valid, invalid, duration, metrics), paused);
                var outcome = await repository.CompleteAsync(session.Id, OwnerId, result, logComplete,
                    TrainingSessionService.ComputeResultFingerprint(session.Id, OwnerId, result, logComplete),
                    Created.AddMinutes(2).AddMilliseconds(submittedOffset), CancellationToken.None);
                Assert.Equal(CompleteSessionStatus.Completed, outcome.Status);
            }
            return session.Id;
        }

        public Task<LeaderboardPage> GetAsync(string exercise = "FixedTarget", string end = "Countdown", string version = "v1",
            string metric = "TargetCount", int pageSize = 50, string? cursor = null) =>
            Service.GetAsync(exercise, end, version, metric, pageSize, cursor, CancellationToken.None);

        public ValueTask DisposeAsync() => Database.DisposeAsync();
    }
}
