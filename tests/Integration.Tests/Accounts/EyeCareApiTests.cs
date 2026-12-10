using System.Security.Claims;
using EsportsTraining.Api.Accounts;
using EsportsTraining.Api.Controllers;
using EsportsTraining.Application.Training;
using EsportsTraining.Infrastructure.Training;
using EsportsTraining.Application.Accounts;
using EsportsTraining.Application.EyeCare;
using EsportsTraining.Domain.Accounts;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Infrastructure.EyeCare;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EsportsTraining.Integration.Tests.Accounts;

public sealed class EyeCareApiTests
{
    [Fact]
    public async Task Rest_must_be_confirmed_after_deadline_before_settings_are_unlocked()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var account = await accounts.ResolveAsync(new ExternalIdentity("issuer", "eye-care-user"), TestContext.Current.CancellationToken);
        var stateRepository = new PostgreSqlEyeCareRepository(database.DataSource);
        var eyeCare = new EyeCareService(stateRepository);
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("iss", "issuer"), new Claim("sub", "eye-care-user")
            }, "test"))
        };
        using var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddLogging().AddControllers().Services.BuildServiceProvider();
        context.RequestServices = services;
        var controller = new EyeCareController(new CurrentAccount(new HttpContextAccessor { HttpContext = context }, accounts), eyeCare)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };

        var initial = Assert.IsType<EyeCareResponse>(Assert.IsType<OkObjectResult>(
            (await controller.Get(TestContext.Current.CancellationToken)).Result).Value);
        Assert.Equal(EyeCareService.DefaultIntervalMinutes, initial.IntervalMinutes);
        Assert.False(initial.IsRestRequired);

        await using (var seed = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET accumulated_training_ms = @accumulated WHERE account_id = @account;
            """))
        {
            seed.Parameters.AddWithValue("accumulated", 20L * EyeCareService.MillisecondsPerMinute);
            seed.Parameters.AddWithValue("account", account.AccountId);
            await seed.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var lowered = Assert.IsType<EyeCareResponse>(Assert.IsType<OkObjectResult>(
            (await controller.UpdateSettings(new UpdateEyeCareSettingsRequest(15), TestContext.Current.CancellationToken)).Result).Value);
        Assert.True(lowered.IsRestRequired);
        Assert.Equal(15, lowered.IntervalMinutes);

        var blocked = Assert.IsAssignableFrom<ObjectResult>((await controller.UpdateSettings(
            new UpdateEyeCareSettingsRequest(60), TestContext.Current.CancellationToken)).Result);
        Assert.Equal(StatusCodes.Status409Conflict, blocked.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(blocked.Value);
        Assert.Equal("EyeCareRestInProgress", problem.Extensions["code"]);

        var premature = Assert.IsAssignableFrom<ObjectResult>((await controller.CompleteRest(
            TestContext.Current.CancellationToken)).Result);
        Assert.Equal(StatusCodes.Status409Conflict, premature.StatusCode);
        Assert.Equal("EyeCareRestNotElapsed", Assert.IsType<ProblemDetails>(premature.Value).Extensions["code"]);

        await using (var expire = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET rest_until_utc = clock_timestamp() - interval '1 second'
            WHERE account_id = @account;
            """))
        {
            expire.Parameters.AddWithValue("account", account.AccountId);
            await expire.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var afterDeadline = Assert.IsType<EyeCareResponse>(Assert.IsType<OkObjectResult>(
            (await controller.Get(TestContext.Current.CancellationToken)).Result).Value);
        Assert.True(afterDeadline.IsRestRequired);
        Assert.True(afterDeadline.RestUntilUtc.GetValueOrDefault() < afterDeadline.ServerTimeUtc);
        var stillBlocked = Assert.IsAssignableFrom<ObjectResult>((await controller.UpdateSettings(
            new UpdateEyeCareSettingsRequest(60), TestContext.Current.CancellationToken)).Result);
        Assert.Equal(StatusCodes.Status409Conflict, stillBlocked.StatusCode);

        var confirmed = Assert.IsType<EyeCareResponse>(Assert.IsType<OkObjectResult>(
            (await controller.CompleteRest(TestContext.Current.CancellationToken)).Result).Value);
        Assert.False(confirmed.IsRestRequired);
        Assert.Null(confirmed.RestUntilUtc);
        Assert.Equal(0, confirmed.AccumulatedTrainingMilliseconds);
        Assert.True(confirmed.TrainingEligibleAfterUtc.GetValueOrDefault() > afterDeadline.RestUntilUtc.GetValueOrDefault());

        var repeated = Assert.IsType<EyeCareResponse>(Assert.IsType<OkObjectResult>(
            (await controller.CompleteRest(TestContext.Current.CancellationToken)).Result).Value);
        Assert.False(repeated.IsRestRequired, "Completion retries are idempotent.");

        var resumed = Assert.IsType<EyeCareResponse>(Assert.IsType<OkObjectResult>(
            (await controller.UpdateSettings(new UpdateEyeCareSettingsRequest(60), TestContext.Current.CancellationToken)).Result).Value);
        Assert.Equal(60, resumed.IntervalMinutes);
        Assert.False(resumed.IsRestRequired);
        Assert.Equal(0, resumed.AccumulatedTrainingMilliseconds);
    }

    [Fact]
    public async Task Training_remains_blocked_after_deadline_until_rest_is_confirmed()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        var identity = new ExternalIdentity("issuer", "training-during-rest");
        var account = await accounts.ResolveAsync(identity, TestContext.Current.CancellationToken);
        await using (var seed = database.DataSource.CreateCommand("""
            INSERT INTO account_eye_care_state (account_id, rest_until_utc)
            VALUES (@account, clock_timestamp() + interval '5 minutes');
            """))
        {
            seed.Parameters.AddWithValue("account", account.AccountId);
            await seed.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        using var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddLogging().AddControllers().Services.BuildServiceProvider();
        var context = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("iss", identity.Issuer), new Claim("sub", identity.Subject)
            }, "test"))
        };
        var sessions = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var current = new CurrentAccount(new HttpContextAccessor { HttpContext = context }, accounts);
        var eyeCare = new EyeCareService(new PostgreSqlEyeCareRepository(database.DataSource));
        var controller = new TrainingController(
            new TrainingSessionService(new EmptyConfigurationCatalog(), sessions, TimeProvider.System),
            sessions, current, eyeCare)
        { ControllerContext = new ControllerContext { HttpContext = context } };
        var request = new CreateSessionRequest(Guid.NewGuid(), "FixedTarget", "TargetCount", 20, null, null);

        var result = Assert.IsType<ConflictObjectResult>(await controller.CreateSession(request, TestContext.Current.CancellationToken));
        Assert.Equal("EyeCareRestInProgress", Assert.IsType<ProblemDetails>(result.Value).Extensions["code"]);

        await using (var expire = database.DataSource.CreateCommand("""
            UPDATE account_eye_care_state SET rest_until_utc = clock_timestamp() - interval '1 second'
            WHERE account_id = @account;
            """))
        {
            expire.Parameters.AddWithValue("account", account.AccountId);
            await expire.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var beforeConfirmation = Assert.IsType<ConflictObjectResult>(await controller.CreateSession(request, TestContext.Current.CancellationToken));
        Assert.Equal("EyeCareRestInProgress", Assert.IsType<ProblemDetails>(beforeConfirmation.Value).Extensions["code"]);
        Assert.Equal(0, await database.CountAsync("training_sessions"));

        var eyeCareController = new EyeCareController(current, eyeCare)
        { ControllerContext = new ControllerContext { HttpContext = context } };
        var completed = Assert.IsType<OkObjectResult>((await eyeCareController.CompleteRest(TestContext.Current.CancellationToken)).Result);
        Assert.False(Assert.IsType<EyeCareResponse>(completed.Value).IsRestRequired);

        var afterConfirmation = await controller.CreateSession(request, TestContext.Current.CancellationToken);
        Assert.IsType<CreatedAtActionResult>(afterConfirmation);
        Assert.Equal(1, await database.CountAsync("training_sessions"));
    }

    [Theory]
    [InlineData(14)]
    [InlineData(61)]
    public async Task Interval_outside_supported_range_is_rejected(int interval)
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var accounts = new PostgreSqlAccountRepository(database.DataSource);
        await accounts.ResolveAsync(new ExternalIdentity("issuer", "invalid-eye-care-user"), TestContext.Current.CancellationToken);
        using var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddLogging().AddControllers().Services.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("iss", "issuer"), new Claim("sub", "invalid-eye-care-user")
        }, "test"));
        var controller = new EyeCareController(
            new CurrentAccount(new HttpContextAccessor { HttpContext = context }, accounts),
            new EyeCareService(new PostgreSqlEyeCareRepository(database.DataSource)))
        { ControllerContext = new ControllerContext { HttpContext = context } };

        var result = Assert.IsAssignableFrom<ObjectResult>((await controller.UpdateSettings(
            new UpdateEyeCareSettingsRequest(interval), TestContext.Current.CancellationToken)).Result);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
    }
}
