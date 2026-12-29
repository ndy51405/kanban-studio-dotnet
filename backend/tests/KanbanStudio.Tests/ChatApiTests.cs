using System.Net;
using System.Net.Http.Json;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Xunit;

namespace KanbanStudio.Tests;

public class ChatApiTests
{
    private class FakeChatService : IAIChatService
    {
        public Func<string, List<ChatMessage>, BoardData, Task<AIChatResponse>>? Handler { get; set; }

        /// <summary>The locale of the last request.</summary>
        public string? LastLocale { get; private set; }

        public Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default)
        {
            LastLocale = locale;
            if (Handler != null)
            {
                return Handler(message, history, currentBoard);
            }
            return Task.FromResult(new AIChatResponse { Reply = "Default fake reply" });
        }
    }

    [Fact]
    public async Task Chat_Conversational_LeavesDbUnchanged()
    {
        var fakeService = new FakeChatService
        {
            Handler = (msg, history, board) => Task.FromResult(new AIChatResponse
            {
                Reply = "Your board looks great! You have 5 columns.",
                Board = null
            })
        };

        using var factory = new CustomWebApplicationFactory { MockChatService = fakeService };
        var client = await factory.CreateAuthenticatedClientAsync();

        var payload = new AIChatRequest
        {
            Message = "How is my board doing?",
            History = new List<ChatMessage>()
        };

        var response = await client.PostAsJsonAsync("/api/chat", payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<AIChatResponse>();
        Assert.NotNull(data);
        Assert.Equal("Your board looks great! You have 5 columns.", data.Reply);
        Assert.Null(data.Board);

        // Verify database board remains unchanged
        var boardResponse = await client.GetAsync("/api/kanban");
        var board = await boardResponse.Content.ReadFromJsonAsync<BoardData>();
        Assert.NotNull(board);
        Assert.Equal(8, board.Cards.Count);
    }

    [Theory]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("en", "en")]
    [InlineData(null, "en")]
    [InlineData("fr", "en")]
    public async Task Chat_PassesTheRequestLocaleToTheAi(string? sent, string expected)
    {
        var fakeService = new FakeChatService();
        using var factory = new CustomWebApplicationFactory { MockChatService = fakeService };
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "Hi", Locale = sent });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, fakeService.LastLocale);
    }

    [Fact]
    public async Task Chat_BoardMutation_PersistsToDb()
    {
        var newCardId = "card-mock-1";
        var fakeService = new FakeChatService
        {
            Handler = (msg, history, board) =>
            {
                board.Cards[newCardId] = new Card
                {
                    Id = newCardId,
                    Title = "Created by AI",
                    Details = "Generated via mock"
                };
                board.Columns[0].CardIds.Add(newCardId);

                return Task.FromResult(new AIChatResponse
                {
                    Reply = "I've added the card 'Created by AI' to Backlog.",
                    Board = board
                });
            }
        };

        using var factory = new CustomWebApplicationFactory { MockChatService = fakeService };
        var client = await factory.CreateAuthenticatedClientAsync();

        var payload = new AIChatRequest
        {
            Message = "Add a card titled 'Created by AI' to Backlog",
            History = new List<ChatMessage>()
        };

        var response = await client.PostAsJsonAsync("/api/chat", payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<AIChatResponse>();
        Assert.NotNull(data);
        Assert.Contains("Created by AI", data.Reply);
        Assert.NotNull(data.Board);
        Assert.True(data.Board.Cards.ContainsKey(newCardId));

        // Verify persisted in the database
        var boardResponse = await client.GetAsync("/api/kanban");
        var persistedBoard = await boardResponse.Content.ReadFromJsonAsync<BoardData>();
        Assert.NotNull(persistedBoard);
        Assert.True(persistedBoard.Cards.ContainsKey(newCardId));
        Assert.Equal("Created by AI", persistedBoard.Cards[newCardId].Title);
        Assert.Contains(newCardId, persistedBoard.Columns[0].CardIds);
    }

    [Fact]
    public async Task Chat_AiBusy_Returns503WithUsageAndWithoutInternalDetails()
    {
        var fakeService = new FakeChatService
        {
            Handler = (msg, history, board) =>
                throw new AiBusyException("internal-detail", new HttpRequestException("upstream-detail"))
        };

        using var factory = new CustomWebApplicationFactory { MockChatService = fakeService };
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "hi", History = [] });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("busy", body);
        Assert.Contains("\"usage\"", body);
        Assert.DoesNotContain("internal-detail", body);
        Assert.DoesNotContain("upstream-detail", body);
    }

    [Fact]
    public async Task Chat_ServiceFailure_Returns500WithoutInternalDetails()
    {
        var fakeService = new FakeChatService
        {
            Handler = (msg, history, board) =>
                throw new HttpRequestException("Gemini 403: API key AIza-secret-detail rejected")
        };

        using var factory = new CustomWebApplicationFactory { MockChatService = fakeService };
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "hi", History = [] });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("AIza", body);
        Assert.Contains("unavailable", body);
    }
}
