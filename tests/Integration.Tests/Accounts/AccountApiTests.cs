using System.Security.Claims;
using System.Text.Json;
using EsportsTraining.Api.Accounts;
using EsportsTraining.Api.Controllers;
using EsportsTraining.Application.Accounts;
using EsportsTraining.Application.EyeCare;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Accounts;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Infrastructure.Training;
using EsportsTraining.Infrastructure.EyeCare;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EsportsTraining.Integration.Tests.Accounts;

public sealed class AccountApiTests
{
    [Fact]
    public async Task Profile_exposes_only_public_fields_and_update_returns_400_or_429_as_applicable()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        using var services = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        var context = Context(services, "issuer", "subject");
        var controller = AccountController(context, accounts);
        var profile = Assert.IsType<AccountProfileResponse>(Assert.IsType<OkObjectResult>(
            (await controller.GetProfile(CancellationToken.None)).Result).Value);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(profile));
        Assert.Equal(new[] { "Nickname", "NicknameUpdatedAtUtc" }, json.RootElement.EnumerateObject().Select(item => item.Name));
        Assert.Equal("玩家", profile.Nickname);
        Assert.Equal(400, Assert.IsType<ObjectResult>(await controller.UpdateNickname(
            new UpdateNicknameRequest("bad\\name"), CancellationToken.None)).StatusCode);
        Assert.Equal(400, Assert.IsType<ObjectResult>(await controller.UpdateNickname(
            new UpdateNicknameRequest("bad\nname"), CancellationToken.None)).StatusCode);
        var updated = Assert.IsType<AccountProfileResponse>(Assert.IsType<OkObjectResult>(await controller.UpdateNickname(
            new UpdateNicknameRequest("  新昵称 😀  "), CancellationToken.None)).Value);
        Assert.Equal("新昵称 😀", updated.Nickname);
        controller = AccountController(Context(services, "issuer", "subject"), accounts);
        var blocked = Assert.IsType<ObjectResult>(await controller.UpdateNickname(new UpdateNicknameRequest("another"), CancellationToken.None));
        Assert.Equal(429, blocked.StatusCode);
        Assert.InRange(int.Parse(controller.Response.Headers.RetryAfter.ToString()), 1, 30);
    }

    [Fact]
    public async Task Sessions_use_internal_account_and_same_subject_from_another_issuer_has_no_access()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        using var services = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        var sessions = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var training = new TrainingSessionService(new EmptyConfigurationCatalog(), sessions, TimeProvider.System);
        var context = Context(services, "issuer-a", "same-subject");
        var controller = new TrainingController(training, sessions, Current(context, accounts), new EyeCareService(new PostgreSqlEyeCareRepository(database.DataSource)))
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
        var id = Guid.NewGuid();
        Assert.IsType<CreatedAtActionResult>(await controller.CreateSession(
            new CreateSessionRequest(id, "FixedTarget", "TargetCount", 20, null, null), CancellationToken.None));
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer-a", "same-subject"), CancellationToken.None);
        Assert.NotNull(await sessions.GetByIdAsync(id, account.AccountId, CancellationToken.None));
        var other = Context(services, "issuer-b", "same-subject");
        var otherController = new TrainingController(training, sessions, Current(other, accounts), new EyeCareService(new PostgreSqlEyeCareRepository(database.DataSource)))
        {
            ControllerContext = new ControllerContext { HttpContext = other }
        };
        Assert.IsType<NotFoundObjectResult>(await otherController.GetSessionById(id, CancellationToken.None));
        var history = Assert.IsType<OkObjectResult>(await otherController.GetHistory(null, null, null, cancellationToken: CancellationToken.None));
        Assert.Empty(Assert.IsType<SessionHistoryPage>(history.Value).Items);
    }

    [Fact]
    public async Task Current_account_requires_an_authenticated_principal_and_both_claims()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        using var services = new ServiceCollection().BuildServiceProvider();
        var anonymous = new DefaultHttpContext { RequestServices = services };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Current(anonymous, accounts).GetAsync(CancellationToken.None));
        var missingIssuer = Context(services, " ", "subject");
        await Assert.ThrowsAsync<ArgumentException>(() => Current(missingIssuer, accounts).GetAsync(CancellationToken.None));
        var missingSubject = Context(services, "issuer", " ");
        await Assert.ThrowsAsync<ArgumentException>(() => Current(missingSubject, accounts).GetAsync(CancellationToken.None));
        Assert.Equal(0, await database.CountAsync("accounts"));
    }

    [Fact]
    public async Task Result_submission_returns_server_calculated_summary_and_rejects_unknown_protocols()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        using var services = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        var context = Context(services, "issuer", "result-user");
        var sessions = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var training = new TrainingSessionService(new EmptyConfigurationCatalog(), sessions, TimeProvider.System);
        var controller = new TrainingController(training, sessions, Current(context, accounts), new EyeCareService(new PostgreSqlEyeCareRepository(database.DataSource)))
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "result-user"), CancellationToken.None);
        var created = DateTimeOffset.UtcNow.AddMinutes(-2);
        created = new DateTimeOffset(created.Ticks - created.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var session = EsportsTraining.Domain.Training.TrainingSession.Create(Guid.NewGuid(), account.AccountId,
            EsportsTraining.Domain.Training.ExerciseType.FixedTarget, EsportsTraining.Domain.Training.EndCondition.TargetCount(20),
            "custom", "{}", false, created);
        await sessions.CreateAsync(session, TrainingSessionService.ComputeCreateFingerprint(session), CancellationToken.None);
        var request = new SubmitSessionResultRequest("1", created, created.AddSeconds(60), 60000, 20, 5, false, true,
            new Dictionary<string, decimal> { ["averageClickIntervalMs"] = 200 },
            new[] { new ConnectivityLogEventRequest(Guid.NewGuid(), 0,
                EsportsTraining.Domain.Training.ConnectivityState.Connected, 0, created) });
        Assert.IsType<BadRequestObjectResult>(await controller.SubmitResult(session.Id, request with { ProtocolVersion = "future" }, CancellationToken.None));
        var response = Assert.IsType<SessionHistoryResponse>(Assert.IsType<OkObjectResult>(
            await controller.SubmitResult(session.Id, request, CancellationToken.None)).Value);
        Assert.Equal(25L, response.TotalClickCount);
        Assert.Equal(25m, response.AllClicksPerMinute);
        Assert.Equal(20m, response.ValidClicksPerMinute);
        Assert.Equal(0.8m, response.ValidClickRate);
        Assert.Equal(200m, response.ExerciseMetrics!["averageClickIntervalMs"]);
        Assert.IsType<OkObjectResult>(await controller.SubmitResult(session.Id, request, CancellationToken.None));
        Assert.Equal(1L, await database.CountAsync("training_sessions"));
        var empty = response with { ActiveDurationMs = 0, ValidClickCount = 0, InvalidClickCount = 0 };
        Assert.Equal(0m, empty.AllClicksPerMinute);
        Assert.Equal(0m, empty.ValidClicksPerMinute);
        Assert.Equal(0m, empty.ValidClickRate);
        var unfinished = response with { ActiveDurationMs = null, ValidClickCount = null, InvalidClickCount = null };
        Assert.Null(unfinished.TotalClickCount);
        Assert.Null(unfinished.AllClicksPerMinute);
        Assert.Null(unfinished.ValidClickRate);
    }

    private static DefaultHttpContext Context(IServiceProvider services, string issuer, string subject) => new()
    {
        RequestServices = services,
        User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("iss", issuer), new Claim("sub", subject) }, "test"))
    };

    private static CurrentAccount Current(HttpContext context, IAccountRepository repository) =>
        new(new HttpContextAccessor { HttpContext = context }, repository);

    private static AccountController AccountController(HttpContext context, IAccountRepository repository) =>
        new(Current(context, repository), repository) { ControllerContext = new ControllerContext { HttpContext = context } };
}

internal sealed class EmptyConfigurationCatalog : ITrainingConfigurationCatalog
{
    public IReadOnlyList<TrainingConfiguration> GetPublished() => Array.Empty<TrainingConfiguration>();
    public TrainingConfiguration? GetPublished(EsportsTraining.Domain.Training.ExerciseType exerciseType, string version) => null;
}
