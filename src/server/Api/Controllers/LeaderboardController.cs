using System.ComponentModel.DataAnnotations;
using EsportsTraining.Application.Leaderboards;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsportsTraining.Api.Controllers;

[ApiController]
[Route("api/v1/leaderboards")]
[Authorize]
public sealed class LeaderboardController(LeaderboardService leaderboards) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery, Required] string exerciseType,
        [FromQuery, Required] string endConditionType,
        [FromQuery, Required] string configurationVersion,
        [FromQuery, Required] string metric,
        [FromQuery] string? cursor = null,
        [FromQuery, Range(1, 100)] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await leaderboards.GetAsync(exerciseType, endConditionType, configurationVersion,
                metric, pageSize, cursor, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, detail: exception.Message);
        }
    }
}
