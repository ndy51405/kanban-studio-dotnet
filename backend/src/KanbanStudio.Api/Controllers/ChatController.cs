using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace KanbanStudio.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ChatController : ControllerBase
{
    public const string InvalidBoardNotice =
        "The AI suggested a board change that was not valid, so your board was not changed. Please try rephrasing.";

    private static readonly HashSet<string> HistoryRoles = ["user", "assistant"];

    private readonly IBoardRepository _boards;
    private readonly IAIChatService _chatService;
    private readonly IAiUsageService _usage;
    private readonly AiLimitsOptions _aiLimits;
    private readonly BoardLimitsOptions _boardLimits;
    private readonly ILogger<ChatController> _logger;

    public ChatController(
        IBoardRepository boards,
        IAIChatService chatService,
        IAiUsageService usage,
        IOptions<AiLimitsOptions> aiLimits,
        IOptions<BoardLimitsOptions> boardLimits,
        ILogger<ChatController> logger)
    {
        _boards = boards;
        _chatService = chatService;
        _usage = usage;
        _aiLimits = aiLimits.Value;
        _boardLimits = boardLimits.Value;
        _logger = logger;
    }

    /// <summary>Today's AI usage and the chat limits, for the chat UI.</summary>
    [HttpGet("usage")]
    public async Task<ActionResult<ChatUsage>> GetUsage(CancellationToken ct) => await _usage.GetUsageAsync(ct);

    [HttpPost]
    [EnableRateLimiting(RateLimits.Chat)]
    [RequestSizeLimit(AiLimitsOptions.ChatRequestMaxBytes)]
    public async Task<IActionResult> Chat([FromBody] AIChatRequest? payload, CancellationToken ct)
    {
        // Checked before anything is counted or sent to Gemini: an oversized request costs nothing.
        if (ValidateRequest(payload) is { } problem)
        {
            return UnprocessableEntity(new { detail = problem });
        }

        var board = await _boards.GetAsync(ct);
        if (board == null)
        {
            return NotFound(new { detail = "Board not found" });
        }

        var quota = await _usage.TryConsumeAsync(ct);
        if (!quota.Allowed)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new { detail = quota.RejectionDetail, usage = quota.Usage });
        }

        try
        {
            var response = await _chatService.ChatAsync(payload!.Message.Trim(), payload.History, board, Locales.Normalize(payload.Locale), ct);
            if (response.Board != null)
            {
                var errors = BoardValidator.Validate(response.Board, _boardLimits);
                if (errors.Count > 0)
                {
                    _logger.LogWarning("Discarded an invalid AI board change: {Errors}", string.Join(" ", errors));
                    response.Board = null;
                    response.Notice = InvalidBoardNotice;
                }
                else
                {
                    await _boards.UpdateFromAiAsync(response.Board, ct);
                }
            }

            response.Usage = quota.Usage;
            return Ok(response);
        }
        catch (AiBusyException ex)
        {
            // A distinct status, so the chat can say "busy, try again shortly" in the user's language.
            _logger.LogWarning(ex, "AI chat request failed because the AI is busy");
            // Not the user's fault, so it does not use up their quota, even if they have just closed the page.
            var usage = await _usage.RefundAsync(quota, CancellationToken.None);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { detail = "The AI assistant is busy right now. Please try again shortly.", usage });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Details (upstream status, response bodies) go to the log, not to the client.
            _logger.LogError(ex, "AI chat request failed");
            return StatusCode(500, new { detail = "The AI assistant is unavailable right now. Please try again later.", usage = quota.Usage });
        }
    }

    private string? ValidateRequest(AIChatRequest? payload)
    {
        if (payload == null || string.IsNullOrWhiteSpace(payload.Message))
        {
            return "Message is required.";
        }
        if (payload.Message.Length > _aiLimits.MessageMaxChars)
        {
            return $"Message is too long: the limit is {_aiLimits.MessageMaxChars} characters.";
        }

        var history = payload.History ?? [];
        payload.History = history;
        if (history.Count > _aiLimits.HistoryMaxMessages)
        {
            return $"Too many history messages: the limit is {_aiLimits.HistoryMaxMessages}.";
        }
        if (history.Any(m => m == null || !HistoryRoles.Contains(m.Role) || m.Content == null))
        {
            return "Each history message needs a role of 'user' or 'assistant' and content.";
        }
        if (history.Sum(m => m.Content.Length) > _aiLimits.HistoryMaxTotalChars)
        {
            return $"History is too long: the limit is {_aiLimits.HistoryMaxTotalChars} characters in total.";
        }

        return null;
    }
}
