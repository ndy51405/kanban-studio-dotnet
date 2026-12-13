using KanbanStudio.Api.Data.Repositories;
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

    [HttpPut]
    public async Task<IActionResult> UpdateBoard([FromBody] BoardData? payload, CancellationToken ct)
    {
        if (payload == null || payload.Columns == null || payload.Cards == null)
        {
            return UnprocessableEntity(new { detail = "Invalid board payload" });
        }

        var success = await _boards.UpdateAsync(payload, ct);
        if (!success)
        {
            return NotFound(new { detail = "Board or user not found" });
        }

        return Ok(payload);
    }

    /// <summary>Throws away the tenant's changes and restores the sample board.</summary>
    [HttpPost("reset")]
    public async Task<IActionResult> ResetBoard(CancellationToken ct)
    {
        var board = await _boards.ResetAsync(ct);
        return board == null ? NotFound(new { detail = "Board not found" }) : Ok(board);
    }
}
