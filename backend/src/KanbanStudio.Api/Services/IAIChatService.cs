using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Services;

public interface IAIChatService
{
    /// <summary>
    /// Answers <paramref name="message"/> about <paramref name="currentBoard"/>, replying in <paramref name="locale"/>
    /// (<c>zh-TW</c> or <c>en</c>).
    /// </summary>
    Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default);
}
