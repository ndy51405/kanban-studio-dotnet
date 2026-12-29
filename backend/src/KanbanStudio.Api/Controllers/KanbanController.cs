using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KanbanStudio.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class KanbanController : ControllerBase
{
    private readonly IBoardRepository _boards;

    public KanbanController(IBoardRepository boards)
    {
        _boards = boards;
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
