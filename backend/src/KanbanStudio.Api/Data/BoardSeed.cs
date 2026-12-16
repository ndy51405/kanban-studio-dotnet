using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Data;

/// <summary>
/// The Sample Board, in each supported locale. Column and card IDs are the same in every locale;
/// only the words differ (docs/adr/0004).
/// </summary>
public static class BoardSeed
{
    private record SampleCard(string Id, string Title, string Details);
    private record SampleColumn(string Id, string Title, string[] CardIds);
    private record Sample(SampleColumn[] Columns, SampleCard[] Cards);

    private static readonly Sample English = new(
        [
            new("col-backlog", "Backlog", ["card-1", "card-2"]),
            new("col-discovery", "Discovery", ["card-3"]),
            new("col-progress", "In Progress", ["card-4", "card-5"]),
            new("col-review", "Review", ["card-6"]),
            new("col-done", "Done", ["card-7", "card-8"]),
        ],
        [
            new("card-1", "Align roadmap themes", "Draft quarterly themes with impact statements and metrics."),
            new("card-2", "Gather customer signals", "Review support tags, sales notes, and churn feedback."),
            new("card-3", "Prototype analytics view", "Sketch initial dashboard layout and key drill-downs."),
            new("card-4", "Refine status language", "Standardize column labels and tone across the board."),
            new("card-5", "Design card layout", "Add hierarchy and spacing for scanning dense lists."),
            new("card-6", "QA micro-interactions", "Verify hover, focus, and loading states."),
            new("card-7", "Ship marketing page", "Final copy approved and asset pack delivered."),
            new("card-8", "Close onboarding sprint", "Document release notes and share internally."),
        ]);

    private static readonly Sample TraditionalChinese = new(
        [
            new("col-backlog", "待辦", ["card-1", "card-2"]),
            new("col-discovery", "探索", ["card-3"]),
            new("col-progress", "進行中", ["card-4", "card-5"]),
            new("col-review", "審查", ["card-6"]),
            new("col-done", "完成", ["card-7", "card-8"]),
        ],
        [
            new("card-1", "對齊路線圖主題", "擬定季度主題，附上影響說明與衡量指標。"),
            new("card-2", "蒐集客戶回饋", "檢視客服標籤、業務筆記與流失原因。"),
            new("card-3", "製作分析頁原型", "草擬儀表板版面與主要的下鑽路徑。"),
            new("card-4", "統一狀態用語", "統一整個看板的欄位名稱與語氣。"),
            new("card-5", "設計卡片版面", "加強層次與間距，方便快速瀏覽大量卡片。"),
            new("card-6", "檢查微互動", "確認 hover、focus 與載入中的狀態。"),
            new("card-7", "上線行銷頁", "文案已定稿，素材包已交付。"),
            new("card-8", "結束新手引導衝刺", "撰寫版本說明並在內部分享。"),
        ]);

    /// <summary>A new copy of the Sample Board in <paramref name="locale"/>; English when it is missing or unknown.</summary>
    public static BoardData Create(string? locale = null)
    {
        var sample = Locales.Normalize(locale) == Locales.ZhTw ? TraditionalChinese : English;
        return new BoardData
        {
            Columns = sample.Columns
                .Select(c => new Column { Id = c.Id, Title = c.Title, CardIds = [.. c.CardIds] })
                .ToList(),
            Cards = sample.Cards.ToDictionary(
                c => c.Id,
                c => new Card { Id = c.Id, Title = c.Title, Details = c.Details }),
        };
    }
}
