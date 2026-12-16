using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace KanbanStudio.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class KanbanController : ControllerBase
{
    private readonly IBoardRepository _boards;
    private readonly BoardLimitsOptions _limits;

    public KanbanController(IBoardRepository boards, IOptions<BoardLimitsOptions> limits)
    {
        _boards = boards;
        _limits = limits.Value;
    }

    [HttpGet]
    public async Task<IActionResult> GetBoard(CancellationToken ct)
    {
        var data = await _boards.GetAsync(ct);
        if (data == null)
        {
            return NotFound(new { detail = "Board not found" });
        }

        return Ok(data);
    }

    [HttpPut]
    [RequestSizeLimit(BoardLimitsOptions.BoardRequestMaxBytes)]
    public async Task<IActionResult> UpdateBoard([FromBody] BoardData? payload, CancellationToken ct)
    {
        var errors = BoardValidator.Validate(payload, _limits);
        if (errors.Count > 0)
        {
            return UnprocessableEntity(new { detail = "Invalid board: " + string.Join(" ", errors.Take(5)) });
        }

        var success = await _boards.UpdateAsync(payload!, ct);
        if (!success)
        {
            return NotFound(new { detail = "Board or user not found" });
        }

        return Ok(payload);
    }

    /// <summary>Puts the board back the way it was before the last AI change.</summary>
    [HttpPost("undo-ai")]
    public async Task<IActionResult> UndoAiChange(CancellationToken ct)
    {
        var board = await _boards.UndoAiChangeAsync(ct);
        return board == null ? NotFound(new { detail = "There is no AI change to undo." }) : Ok(board);
    }

    /// <summary>Throws away the tenant's changes and restores the sample board, in the Locale the body names.</summary>
    [HttpPost("reset")]
    public async Task<IActionResult> ResetBoard([FromBody] ResetBoardRequest? payload, CancellationToken ct)
    {
        var board = await _boards.ResetAsync(Locales.Normalize(payload?.Locale), ct);
        return board == null ? NotFound(new { detail = "Board not found" }) : Ok(board);
    }
}
