using System.ComponentModel.DataAnnotations;
using EsportsTraining.Api.Accounts;
using EsportsTraining.Application.EyeCare;
using System.Text.Json;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Training;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsportsTraining.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class TrainingController : ControllerBase
{
    private readonly TrainingSessionService _training;
    private readonly CurrentAccount _currentAccount;
    private readonly ITrainingSessionRepository _sessions;
    private readonly EyeCareService _eyeCare;

    public TrainingController(
        TrainingSessionService training,
        ITrainingSessionRepository sessions,
        CurrentAccount currentAccount,
        EyeCareService eyeCare)
    {
        _training = training;
        _currentAccount = currentAccount;
        _sessions = sessions;
        _eyeCare = eyeCare;
    }

    [HttpGet("training-configs")]
    public ActionResult<IReadOnlyList<TrainingConfigurationResponse>> GetConfigurations(
        [FromQuery] string? exerciseType)
    {
        var configurations = _training.GetPublishedConfigurations();
        if (!string.IsNullOrWhiteSpace(exerciseType))
        {
            if (!Enum.TryParse<ExerciseType>(exerciseType, true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return BadRequest(Problem("Unsupported exerciseType."));
            }

            configurations = configurations.Where(item => item.ExerciseType == parsed).ToArray();
        }

        return Ok(configurations.Select(item => new TrainingConfigurationResponse(
            item.ExerciseType.ToString(),
            item.Version,
            item.EndCondition.Type.ToString(),
            item.EndCondition.Value,
            JsonDocument.Parse(item.SnapshotJson).RootElement.Clone())).ToArray());
    }

    [HttpPost("sessions")]
    public async Task<IActionResult> CreateSession(
        [FromBody] CreateSessionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var ownerId = await GetOwnerIdAsync(cancellationToken);
            var result = await _training.CreateAsync(
                ownerId,
                new CreateTrainingSessionCommand(
                    request.SessionId,
                    request.ExerciseType,
                    request.EndConditionType,
                    request.EndConditionValue,
                    request.StandardConfigurationVersion,
                    request.CustomConfigurationSnapshot?.GetRawText()),
                cancellationToken);

            if (result is null)
            {
                return NotFound(Problem("The requested published training configuration was not found."));
            }

            if (result.Status == CreateSessionStatus.EyeCareRestRequired)
            {
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Eye-care rest is in progress.",
                    Detail = "A new training session cannot be started until the required rest period has elapsed and is confirmed."
                };
                problem.Extensions["code"] = "EyeCareRestInProgress";
                return Conflict(problem);
            }

            if (result.Session is null) throw new InvalidOperationException("The session operation returned no session.");
            var response = ToHistoryResponse(result.Session);
            return result.Status switch
            {
                CreateSessionStatus.Created => CreatedAtAction(
                    nameof(GetSessionById),
                    new { sessionId = result.Session.SessionId },
                    response),
                CreateSessionStatus.Replayed => Ok(response),
                CreateSessionStatus.Expired => StatusCode(
                    StatusCodes.Status410Gone,
                    Problem("The session ID belongs to an expired session.")),
                _ => Conflict(Problem("The session ID is already in use with different content."))
            };
        }
        catch (ArgumentException exception)
        {
            return BadRequest(Problem(exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(Problem(exception.Message));
        }
    }

    [HttpGet("sessions/{sessionId:guid}")]
    public async Task<IActionResult> GetSessionById(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var item = await _sessions.GetByIdAsync(sessionId, await GetOwnerIdAsync(cancellationToken), cancellationToken);
        return item is null
            ? NotFound(Problem("Session not found."))
            : Ok(ToHistoryResponse(item));
    }

    [HttpPost("sessions/{sessionId:guid}/connectivity-log")]
    public async Task<IActionResult> AppendConnectivityLog(
        Guid sessionId,
        [FromBody] ConnectivityLogBatchRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var events = request.Events.Select(item => new ConnectivityLogEvent(
                item.EventId,
                item.Sequence,
                item.State,
                item.ElapsedSinceSessionStartMs,
                item.ObservedAtUtc)).ToArray();
            var outcome = await _training.AppendConnectivityEventsAsync(
                sessionId,
                await GetOwnerIdAsync(cancellationToken),
                events,
                cancellationToken);

            return outcome.Status switch
            {
                AppendConnectivityStatus.Appended => Ok(new { acceptedEventCount = outcome.AcceptedEventCount }),
                AppendConnectivityStatus.Replayed => Ok(new { acceptedEventCount = 0 }),
                AppendConnectivityStatus.NotFound => NotFound(Problem("Session not found.")),
                AppendConnectivityStatus.Expired => StatusCode(StatusCodes.Status410Gone, Problem("Session expired.")),
                _ => Conflict(Problem("Connectivity events cannot be appended to a completed session."))
            };
        }
        catch (ArgumentException exception)
        {
            return BadRequest(Problem(exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(Problem(exception.Message));
        }
    }

    [HttpPost("sessions/{sessionId:guid}/result")]
    public async Task<IActionResult> SubmitResult(
        Guid sessionId,
        [FromBody] SubmitSessionResultRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!string.Equals(request.ProtocolVersion, "1", StringComparison.Ordinal))
            {
                return BadRequest(Problem("Unsupported result protocol version; expected '1'."));
            }
            var ownerId = await GetOwnerIdAsync(cancellationToken);
            var pendingEvents = request.ConnectivityEvents.Select(item => new ConnectivityLogEvent(
                item.EventId,
                item.Sequence,
                item.State,
                item.ElapsedSinceSessionStartMs,
                item.ObservedAtUtc)).ToArray();

            if (pendingEvents.Length > 0)
            {
                var appendOutcome = await _training.AppendConnectivityEventsAsync(
                    sessionId,
                    ownerId,
                    pendingEvents,
                    cancellationToken);
                if (appendOutcome.Status == AppendConnectivityStatus.NotFound)
                {
                    return NotFound(Problem("Session not found."));
                }
                if (appendOutcome.Status == AppendConnectivityStatus.Expired)
                {
                    return StatusCode(StatusCodes.Status410Gone, Problem("Session expired."));
                }
                if (appendOutcome.Status == AppendConnectivityStatus.Conflict)
                {
                    return Conflict(Problem("Connectivity events conflict with the stored session log."));
                }
                if (appendOutcome.Status == AppendConnectivityStatus.Completed)
                {
                    return Conflict(Problem("Connectivity events must be uploaded before result submission."));
                }
            }

            var metrics = new TrainingMetrics(
                request.ValidClickCount,
                request.InvalidClickCount,
                request.ActiveDurationMs,
                request.ExerciseMetrics);
            var result = new TrainingResult(
                request.StartedAtUtc,
                request.EndedAtUtc,
                metrics,
                request.PauseOccurred);
            var fingerprint = TrainingSessionService.ComputeResultFingerprint(
                sessionId,
                ownerId,
                result,
                request.ConnectivityLogComplete);
            var outcome = await _training.CompleteAsync(
                sessionId,
                ownerId,
                result,
                request.ConnectivityLogComplete,
                fingerprint,
                cancellationToken);

            if (outcome.Status is CompleteSessionStatus.Completed or CompleteSessionStatus.Replayed)
            {
                await _eyeCare.RecordCompletedSessionAsync(ownerId, sessionId, request.ActiveDurationMs, cancellationToken);
            }

            return outcome.Status switch
            {
                CompleteSessionStatus.Completed => Ok(ToHistoryResponse(outcome.Session!)),
                CompleteSessionStatus.Replayed => Ok(ToHistoryResponse(outcome.Session!)),
                CompleteSessionStatus.NotFound => NotFound(Problem("Session not found.")),
                CompleteSessionStatus.Expired => StatusCode(StatusCodes.Status410Gone, Problem("Session expired.")),
                _ => Conflict(Problem("A result has already been submitted with different content."))
            };
        }
        catch (ArgumentException exception)
        {
            return BadRequest(Problem(exception.Message));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(Problem(exception.Message));
        }
    }

    [HttpGet("sessions")]
    public async Task<IActionResult> GetHistory(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? cursor,
        [FromQuery, Range(1, 100)] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (from.HasValue && to.HasValue && from.Value >= to.Value)
        {
            return BadRequest(Problem("The from value must be earlier than the to value."));
        }

        DateTimeOffset? beforeSubmittedAt = null;
        Guid? beforeSessionId = null;
        if (!string.IsNullOrWhiteSpace(cursor) && !TryDecodeCursor(cursor, out beforeSubmittedAt, out beforeSessionId))
        {
            return BadRequest(Problem("The history cursor is invalid."));
        }

        var items = await _sessions.GetHistoryAsync(
            await GetOwnerIdAsync(cancellationToken),
            from,
            to,
            pageSize,
            beforeSubmittedAt,
            beforeSessionId,
            cancellationToken);
        var nextCursor = items.Count == pageSize
            ? EncodeCursor(items[^1].ResultSubmittedAtUtc!.Value, items[^1].SessionId)
            : null;
        return Ok(new SessionHistoryPage(items.Select(ToHistoryResponse).ToArray(), nextCursor));
    }

    private async Task<Guid> GetOwnerIdAsync(CancellationToken cancellationToken) =>
        (await _currentAccount.GetAsync(cancellationToken)).AccountId;

    private static SessionHistoryResponse ToHistoryResponse(SessionHistoryItem item) => new(
        item.SessionId,
        item.ExerciseType,
        item.EndConditionType,
        item.EndConditionValue,
        item.ConfigurationVersion,
        JsonDocument.Parse(item.ConfigurationSnapshotJson).RootElement.Clone(),
        item.Lifecycle,
        item.ResultValidity,
        item.InvalidReasonCodes,
        item.RankingScope,
        item.SyncStatus,
        item.CreatedAtUtc,
        item.ExpiresAtUtc,
        item.StartedAtUtc,
        item.EndedAtUtc,
        item.ResultSubmittedAtUtc,
        item.ActiveDurationMs,
        item.ValidClickCount,
        item.InvalidClickCount,
        item.ExerciseMetricsJson is null
            ? new Dictionary<string, decimal>()
            : JsonSerializer.Deserialize<Dictionary<string, decimal>>(item.ExerciseMetricsJson));

    private static ProblemDetails Problem(string detail) => new() { Title = "Request could not be completed.", Detail = detail };

    private static string EncodeCursor(DateTimeOffset submittedAtUtc, Guid sessionId) => Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes($"{submittedAtUtc.ToUniversalTime():O}|{sessionId:D}"));

    private static bool TryDecodeCursor(
        string cursor,
        out DateTimeOffset? submittedAtUtc,
        out Guid? sessionId)
    {
        submittedAtUtc = null;
        sessionId = null;
        try
        {
            var parts = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|', 2);
            if (parts.Length == 2 &&
                DateTimeOffset.TryParse(parts[0], out var parsedDate) &&
                Guid.TryParse(parts[1], out var parsedId))
            {
                submittedAtUtc = parsedDate.ToUniversalTime();
                sessionId = parsedId;
                return true;
            }
        }
        catch (FormatException)
        {
        }

        return false;
    }
}

public sealed record CreateSessionRequest(
    [param: Required] Guid SessionId,
    [param: Required] string ExerciseType,
    [param: Required] string EndConditionType,
    int EndConditionValue,
    string? StandardConfigurationVersion,
    JsonElement? CustomConfigurationSnapshot);

public sealed record ConnectivityLogEventRequest(
    [param: Required] Guid EventId,
    [param: Range(0, long.MaxValue)] long Sequence,
    [param: EnumDataType(typeof(ConnectivityState))] ConnectivityState State,
    [param: Range(0, long.MaxValue)] long ElapsedSinceSessionStartMs,
    DateTimeOffset ObservedAtUtc);

public sealed record ConnectivityLogBatchRequest(
    [param: Required, MinLength(1), MaxLength(500)] IReadOnlyList<ConnectivityLogEventRequest> Events);

public sealed record SubmitSessionResultRequest(
    [param: Required] string ProtocolVersion,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    [param: Range(0, long.MaxValue)] long ActiveDurationMs,
    [param: Range(0, long.MaxValue)] long ValidClickCount,
    [param: Range(0, long.MaxValue)] long InvalidClickCount,
    bool PauseOccurred,
    bool ConnectivityLogComplete,
    [param: MaxLength(200)] IReadOnlyDictionary<string, decimal> ExerciseMetrics,
    [param: MaxLength(500)] IReadOnlyList<ConnectivityLogEventRequest> ConnectivityEvents);

public sealed record TrainingConfigurationResponse(
    string ExerciseType,
    string Version,
    string EndConditionType,
    int EndConditionValue,
    JsonElement Snapshot);

public sealed record SessionHistoryResponse(
    Guid SessionId,
    string ExerciseType,
    string EndConditionType,
    int EndConditionValue,
    string ConfigurationVersion,
    JsonElement ConfigurationSnapshot,
    string Lifecycle,
    string? ResultValidity,
    IReadOnlyList<string> InvalidReasonCodes,
    string? RankingScope,
    string SyncStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? EndedAtUtc,
    DateTimeOffset? ResultSubmittedAtUtc,
    long? ActiveDurationMs,
    long? ValidClickCount,
    long? InvalidClickCount,
    IReadOnlyDictionary<string, decimal>? ExerciseMetrics)
{
    public long? TotalClickCount => ValidClickCount is { } valid && InvalidClickCount is { } invalid
        ? checked(valid + invalid) : null;
    public decimal? AllClicksPerMinute => ActiveDurationMs is null ? null : ActiveDurationMs == 0 ? 0m
        : TotalClickCount * 60000m / ActiveDurationMs;
    public decimal? ValidClicksPerMinute => ActiveDurationMs is null ? null : ActiveDurationMs == 0 ? 0m
        : ValidClickCount * 60000m / ActiveDurationMs;
    public decimal? ValidClickRate => TotalClickCount is null ? null : TotalClickCount == 0 ? 0m
        : ValidClickCount / (decimal?)TotalClickCount;
}

public sealed record SessionHistoryPage(
    IReadOnlyList<SessionHistoryResponse> Items,
    string? NextCursor);
