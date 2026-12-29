using KanbanStudio.Api.Data;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace KanbanStudio.Api.Controllers;

/// <summary>
/// Changes a board one card or column at a time. Changing or deleting something needs its version in <c>If-Match</c>:
/// 428 when the header is missing, 409 with the current state when the version is out of date.
/// </summary>
[ApiController]
[Authorize]
[Route("api/boards")]
[RequestSizeLimit(BoardLimitsOptions.ItemRequestMaxBytes)]
public class BoardsController : ControllerBase
{
    private readonly BoardEditor _boards;

    public BoardsController(BoardEditor boards)
    {
        _boards = boards;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await _boards.ListAsync(ct));

    [HttpGet("{boardId:long}")]
    public async Task<IActionResult> Get(long boardId, CancellationToken ct) =>
        await _boards.GetAsync(boardId, ct) is { } board ? Ok(board) : NotFound(new { detail = "Board not found" });

    [HttpPost("{boardId:long}/cards")]
    public async Task<IActionResult> CreateCard(long boardId, [FromBody] CreateCardRequest? body, CancellationToken ct) =>
        body == null ? InvalidBody() : Respond(await _boards.CreateCardAsync(boardId, body, ct), StatusCodes.Status201Created);

    [HttpPatch("{boardId:long}/cards/{cardId}")]
    public async Task<IActionResult> UpdateCard(long boardId, string cardId, [FromBody] UpdateCardRequest? body, CancellationToken ct) =>
        CheckIfMatch(out var version) ?? (body == null ? InvalidBody() : Respond(await _boards.UpdateCardAsync(boardId, cardId, version, body, ct)));

    [HttpPost("{boardId:long}/cards/{cardId}/move")]
    public async Task<IActionResult> MoveCard(long boardId, string cardId, [FromBody] MoveCardRequest? body, CancellationToken ct) =>
        CheckIfMatch(out var version) ?? (body == null ? InvalidBody() : Respond(await _boards.MoveCardAsync(boardId, cardId, version, body, ct)));

    [HttpDelete("{boardId:long}/cards/{cardId}")]
    public async Task<IActionResult> DeleteCard(long boardId, string cardId, CancellationToken ct) =>
        CheckIfMatch(out var version) ?? Respond(await _boards.DeleteCardAsync(boardId, cardId, version, ct), StatusCodes.Status204NoContent);

    [HttpPost("{boardId:long}/columns")]
    public async Task<IActionResult> CreateColumn(long boardId, [FromBody] CreateColumnRequest? body, CancellationToken ct) =>
        body == null ? InvalidBody() : Respond(await _boards.CreateColumnAsync(boardId, body, ct), StatusCodes.Status201Created);

    [HttpPatch("{boardId:long}/columns/{columnId}")]
    public async Task<IActionResult> UpdateColumn(long boardId, string columnId, [FromBody] UpdateColumnRequest? body, CancellationToken ct) =>
        CheckIfMatch(out var version) ?? (body == null ? InvalidBody() : Respond(await _boards.UpdateColumnAsync(boardId, columnId, version, body, ct)));

    /// <summary>Reads the version from If-Match (<c>"123"</c>), or returns the response that says what is wrong with it.</summary>
    private ObjectResult? CheckIfMatch(out uint version)
    {
        version = 0;
        var header = Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return StatusCode(StatusCodes.Status428PreconditionRequired,
                new { detail = "Send the version you are changing in the If-Match header." });
        }
        return EntityTagHeaderValue.TryParse(header, out var tag) && uint.TryParse(tag.Tag.AsSpan().Trim('"'), out version)
            ? null
            : BadRequest(new { detail = "The If-Match header must be one version in quotes, such as \"123\"." });
    }

    private UnprocessableEntityObjectResult InvalidBody() => UnprocessableEntity(new { detail = "The request body is not valid." });

    private IActionResult Respond<T>(EditResult<T> result, int successStatus = StatusCodes.Status200OK) where T : class
    {
        switch (result.Outcome)
        {
            case EditOutcome.NotFound:
                return NotFound(new { detail = result.Detail });
            case EditOutcome.Invalid:
                return UnprocessableEntity(new { detail = result.Detail });
            case EditOutcome.Conflict:
                SetETag(result.Value);
                return Conflict(new { detail = result.Detail, current = result.Value });
            case EditOutcome.Done when successStatus == StatusCodes.Status204NoContent:
                return NoContent();
            default:
                SetETag(result.Value);
                return StatusCode(successStatus, result.Value);
        }
    }

    private void SetETag(object? value)
    {
        var version = value switch { CardView card => card.Version, ColumnView column => column.Version, _ => 0u };
        Response.Headers.ETag = $"\"{version}\"";
    }
}
