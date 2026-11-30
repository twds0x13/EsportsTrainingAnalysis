using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EsportsTraining.Api.Accounts;
using EsportsTraining.Application.Accounts;
using EsportsTraining.Domain.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsportsTraining.Api.Controllers;

[ApiController]
[Route("api/v1/account")]
[Authorize]
public sealed class AccountController(CurrentAccount currentAccount, IAccountRepository accounts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AccountProfileResponse>> GetProfile(CancellationToken cancellationToken)
    {
        var profile = await currentAccount.GetAsync(cancellationToken);
        return Ok(ToResponse(profile));
    }

    [HttpPut("nickname")]
    public async Task<IActionResult> UpdateNickname(
        [FromBody] UpdateNicknameRequest request,
        CancellationToken cancellationToken)
    {
        PublicNickname nickname;
        try
        {
            nickname = PublicNickname.Create(request.Nickname);
        }
        catch (ArgumentException exception)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: exception.Message);
        }

        var profile = await currentAccount.GetAsync(cancellationToken);
        var outcome = await accounts.UpdateNicknameAsync(profile.AccountId, nickname, cancellationToken);
        if (!outcome.Updated)
        {
            Response.Headers.RetryAfter = outcome.RetryAfterSeconds!.Value.ToString(CultureInfo.InvariantCulture);
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                detail: "Nickname can be updated at most once every 30 seconds.");
        }
        return Ok(ToResponse(outcome.Profile));
    }

    private static AccountProfileResponse ToResponse(AccountProfile profile) =>
        new(profile.Nickname, profile.NicknameUpdatedAtUtc);
}

public sealed record UpdateNicknameRequest([Required] string Nickname);

public sealed record AccountProfileResponse(string Nickname, DateTimeOffset? NicknameUpdatedAtUtc);
