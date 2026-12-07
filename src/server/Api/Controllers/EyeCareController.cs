using System.ComponentModel.DataAnnotations;
using EsportsTraining.Api.Accounts;
using EsportsTraining.Application.EyeCare;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsportsTraining.Api.Controllers;

[ApiController]
[Route("api/v1/account/eye-care")]
[Authorize]
public sealed class EyeCareController(CurrentAccount currentAccount, EyeCareService eyeCare) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<EyeCareResponse>> Get(CancellationToken cancellationToken)
    {
        var account = await currentAccount.GetAsync(cancellationToken);
        return Ok(ToResponse(await eyeCare.GetAsync(account.AccountId, cancellationToken)));
    }

    [HttpPost("complete-rest")]
    public async Task<ActionResult<EyeCareResponse>> CompleteRest(CancellationToken cancellationToken)
    {
        var account = await currentAccount.GetAsync(cancellationToken);
        var outcome = await eyeCare.CompleteRestAsync(account.AccountId, cancellationToken);
        if (outcome.Status == CompleteEyeCareRestStatus.NotElapsed)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Eye-care rest has not elapsed.",
                Detail = "The rest period must finish before it can be confirmed."
            };
            problem.Extensions["code"] = "EyeCareRestNotElapsed";
            problem.Extensions["restUntilUtc"] = outcome.State.RestUntilUtc;
            return Conflict(problem);
        }

        return Ok(ToResponse(outcome.State));
    }

    [HttpPost("resume")]
    public async Task<ActionResult<EyeCareResponse>> ResumeAfterApplicationClose(
        [FromBody] ApplicationResumeRequest request,
        CancellationToken cancellationToken)
    {
        var account = await currentAccount.GetAsync(cancellationToken);
        try
        {
            var state = await eyeCare.RecordApplicationResumeAsync(
                account.AccountId, request.ClosedDurationMilliseconds, cancellationToken);
            return Ok(ToResponse(state));
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(Problem(statusCode: StatusCodes.Status400BadRequest, detail: exception.Message));
        }
    }

    [HttpPut("settings")]
    public async Task<ActionResult<EyeCareResponse>> UpdateSettings(
        [FromBody] UpdateEyeCareSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var account = await currentAccount.GetAsync(cancellationToken);
        try
        {
            var outcome = await eyeCare.UpdateIntervalAsync(account.AccountId, request.IntervalMinutes, cancellationToken);
            if (outcome.Status == UpdateEyeCareIntervalStatus.RestInProgress)
            {
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Eye-care rest is in progress.",
                    Detail = "Eye-care settings cannot be changed until the rest period has elapsed and is confirmed."
                };
                problem.Extensions["code"] = "EyeCareRestInProgress";
                problem.Extensions["restUntilUtc"] = outcome.State.RestUntilUtc;
                return Conflict(problem);
            }

            return Ok(ToResponse(outcome.State));
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(Problem(statusCode: StatusCodes.Status400BadRequest, detail: exception.Message));
        }
    }

    private static EyeCareResponse ToResponse(EyeCareState state) => new(
        state.IntervalMinutes,
        state.AccumulatedTrainingMilliseconds,
        state.RestUntilUtc,
        state.TrainingEligibleAfterUtc,
        state.ServerTimeUtc,
        state.IsRestRequired);
}

public sealed record UpdateEyeCareSettingsRequest(
    [param: Required, Range(15, 60)] int IntervalMinutes);

public sealed record ApplicationResumeRequest(
    [param: Range(0, long.MaxValue)] long ClosedDurationMilliseconds);

public sealed record EyeCareResponse(
    int IntervalMinutes,
    long AccumulatedTrainingMilliseconds,
    DateTimeOffset? RestUntilUtc,
    DateTimeOffset? TrainingEligibleAfterUtc,
    DateTimeOffset ServerTimeUtc,
    bool IsRestRequired);
