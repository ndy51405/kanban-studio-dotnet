using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Data;

public static class BoardSeed
{
    public static BoardData Create()
    {
        return new BoardData
        {
            Columns = new List<Column>
            {
                new() { Id = "col-backlog", Title = "Backlog", CardIds = new() { "card-1", "card-2" } },
                new() { Id = "col-discovery", Title = "Discovery", CardIds = new() { "card-3" } },
                new() { Id = "col-progress", Title = "In Progress", CardIds = new() { "card-4", "card-5" } },
                new() { Id = "col-review", Title = "Review", CardIds = new() { "card-6" } },
                new() { Id = "col-done", Title = "Done", CardIds = new() { "card-7", "card-8" } }
            },
            Cards = new Dictionary<string, Card>
            {
                ["card-1"] = new()
                {
                    Id = "card-1",
                    Title = "Align roadmap themes",
                    Details = "Draft quarterly themes with impact statements and metrics."
                },
                ["card-2"] = new()
                {
                    Id = "card-2",
                    Title = "Gather customer signals",
                    Details = "Review support tags, sales notes, and churn feedback."
                },
                ["card-3"] = new()
                {
                    Id = "card-3",
                    Title = "Prototype analytics view",
                    Details = "Sketch initial dashboard layout and key drill-downs."
                },
                ["card-4"] = new()
                {
                    Id = "card-4",
                    Title = "Refine status language",
                    Details = "Standardize column labels and tone across the board."
                },
                ["card-5"] = new()
                {
                    Id = "card-5",
                    Title = "Design card layout",
                    Details = "Add hierarchy and spacing for scanning dense lists."
                },
                ["card-6"] = new()
                {
                    Id = "card-6",
                    Title = "QA micro-interactions",
                    Details = "Verify hover, focus, and loading states."
                },
                ["card-7"] = new()
                {
                    Id = "card-7",
                    Title = "Ship marketing page",
                    Details = "Final copy approved and asset pack delivered."
                },
                ["card-8"] = new()
                {
                    Id = "card-8",
                    Title = "Close onboarding sprint",
                    Details = "Document release notes and share internally."
                }
            }
        };
    }
}
