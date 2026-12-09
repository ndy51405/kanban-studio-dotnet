using KanbanStudio.Api.Data;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace KanbanStudio.Api.Controllers;

[ApiController]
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
        var data = await _boards.GetByUsernameAsync(DbInitializer.DefaultUsername, ct);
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

        var success = await _boards.UpdateAsync(DbInitializer.DefaultUsername, payload, ct);
        if (!success)
        {
            return NotFound(new { detail = "Board or user not found" });
        }

        return Ok(payload);
    }
}
