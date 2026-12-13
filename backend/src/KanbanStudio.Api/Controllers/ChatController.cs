using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using KanbanStudio.Api.Auth;

namespace KanbanStudio.Api.Controllers;

[ApiController]
[Authorize]
[EnableRateLimiting(RateLimits.Chat)]
[Route("api/[controller]")]
public class ChatController : ControllerBase
{
    private readonly IBoardRepository _boards;
    private readonly IAIChatService _chatService;
    private readonly ILogger<ChatController> _logger;

    public ChatController(IBoardRepository boards, IAIChatService chatService, ILogger<ChatController> logger)
    {
        _boards = boards;
        _chatService = chatService;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Chat([FromBody] AIChatRequest payload, CancellationToken ct)
    {
        var board = await _boards.GetAsync(ct);
        if (board == null)
        {
            return NotFound(new { detail = "Board not found" });
        }

        try
        {
            var response = await _chatService.ChatAsync(payload.Message, payload.History, board, ct);
            if (response.Board != null)
            {
                await _boards.UpdateAsync(response.Board, ct);
            }
            return Ok(response);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Details (upstream status, response bodies) go to the log, not to the client.
            _logger.LogError(ex, "AI chat request failed");
            return StatusCode(500, new { detail = "The AI assistant is unavailable right now. Please try again later." });
        }
    }
}
