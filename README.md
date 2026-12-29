# Kanban Studio

一個結合 **AI 專案助理**的看板（Kanban）網站。拖放卡片管理工作，也可以直接用自然語言請 AI 新增、移動、修改卡片，或詢問看板的現況。

- **線上網址**：https://kanban.andychoutw.com （Google Cloud Run，asia-east1）
- **技術**：React 19 + TypeScript ／ ASP.NET Core 10 ／ PostgreSQL ／ Google Gemini ／ Cloud Run ／ Terraform ／ GitHub Actions

---

## 這個專案讓我學到的事

1. **用 AI 原生（AI-native）的工作流程從零打造產品**：用 `/grill-with-docs` 讓 AI 反覆追問，釐清產品規格與設計決策；以 TDD 搭配多個 AI agent 平行開發（swarm）；最後由我以 human-in-the-loop 的方式審核每個 PR。
2. **建置 CI/CD**：本機以 Docker Compose 開發測試，開 PR 時，GitHub Actions 自動跑單元測試與整合測試；merge 後自動部署到 Google Cloud Run，搭配 Cloud SQL for PostgreSQL，完成全雲端的雲原生（cloud-native）應用。
3. **在既有應用中加入 AI 功能**：用自然語言取代原本的人工輸入作業，為企業的 AI 轉型累積實作經驗。
4. **安全與多租戶**：分階段實作多租戶隔離架構；以 IAM 控管雲端權限，以 Secret Manager 保管機密，API Key、密碼等敏感資訊都不寫進程式碼或映像檔。

---

## 網站功能

| 功能 | 說明 |
| :--- | :--- |
| 帳號註冊與登入 | 用帳號密碼註冊，馬上得到自己的工作區和一份範例看板 |
| 看板操作 | 5 個欄位；拖放移動卡片、新增／編輯／刪除卡片、重新命名欄位，每次變更自動存檔 |
| **AI 專案助理** | 在側邊欄用自然語言下指令或發問，AI 直接修改看板（詳見下一節） |
| 重置為範本資料 | 一鍵把看板還原成範例內容，方便示範 |
| 多租戶隔離 | 每個帳號是獨立的租戶，彼此看不到也改不到對方的資料 |

---

## AI 的應用

### 用自然語言管理看板

打開右側的 **AI Assistant**，可以這樣說（中英文皆可）：

- 「Add a card 'Prepare demo slides' to Backlog」：新增卡片
- 「Move 'Align roadmap themes' to In Progress」：移動卡片
- 「What cards do I have in Progress?」：詢問現況，不修改看板
- 也可以要求修改卡片內容、刪除卡片、重新命名欄位，或請它給規劃建議

AI 修改看板後，畫面會立即更新，變更也會存進資料庫。

### 運作方式

```mermaid
sequenceDiagram
    participant U as 使用者
    participant F as 前端 ChatSidebar
    participant A as API /api/chat
    participant D as PostgreSQL
    participant G as Gemini
    U->>F: 「把 X 移到 In Progress」
    F->>A: 訊息 + 對話歷史（JWT）
    A->>D: 讀取「這個租戶」的看板
    A->>G: 系統指令 + 目前看板 JSON + 對話歷史<br/>（要求依 JSON Schema 回覆）
    G-->>A: { reply, board | null }
    alt board 不是 null（要修改看板）
        A->>D: 寫回這個租戶的看板
    end
    A-->>F: 回覆文字與新看板
    F-->>U: 顯示回覆，看板即時更新
```

- **結構化輸出**：呼叫 Gemini 時指定 `responseMimeType: application/json` 和 `responseSchema`，模型必須回傳 `{ reply, board }`。純聊天或詢問時 `board` 為 `null`，看板不會被改動；要修改時回傳完整的新看板。後端不需要解析自由文字。
- **情境感知**：每次請求都附上目前的看板 JSON 和對話歷史，AI 知道有哪些欄位、卡片和 ID，能正確處理「把剛剛那張卡移到 Done」這類指令。
- **穩定輸出**：系統指令規定保留未變動的卡片與 ID、新卡片 ID 的格式、刪除與移動的規則；`temperature` 設為 0.2，降低隨機性。
- **模型備援**：預設使用 `gemini-3.5-flash-lite`；後端遇到 429、5xx（模型忙碌或暫時故障）會先短暫重試，仍失敗就改用 `gemini-3.8-flash`，整個請求最多 45 秒。兩個模型都忙碌時，前端會顯示「AI 忙碌中，請稍後再試」。模型可以用 `GEMINI_MODEL` 環境變數切換。

### 安全與成本控管

- **租戶隔離**：AI 讀寫的看板經過和一般 API 相同的租戶過濾，只能看到、改到目前登入帳號的資料。
- **流量限制**：AI 對話每個租戶每分鐘最多 10 次，避免 Gemini 額度被濫用。
- **金鑰保護**：Gemini API 金鑰存在 GCP Secret Manager，以環境變數注入，不進版控。
- **錯誤不外洩**：Gemini 呼叫失敗時，詳細錯誤只寫進日誌，前端只看到一般性的錯誤訊息。
- **可測試**：AI 服務透過 `IAIChatService` 介面注入，整合測試用假的服務驗證「聊天不改看板」和「修改會存檔」；Gemini 客戶端則用模擬的 HTTP 回應測試。

### 下一步

目前 AI 修改看板是「回傳整份看板再覆寫」。看板變大時較耗 token，模型漏掉卡片時也有遺失資料的風險。規劃改用 **Gemini function calling**（`create_card`、`move_card` 等原子操作）、串流回覆、對話紀錄與 token 用量統計，詳見 [docs/PLAN.md](docs/PLAN.md) 4.3 節。

---

## 技術棧

| 層 | 技術 |
| :--- | :--- |
| 前端 | React 19、TypeScript、Vite 6、Tailwind CSS 4、`@dnd-kit`（拖放）、Vitest + Testing Library |
| 後端 | ASP.NET Core 10 Web API（Controllers）、EF Core 10 + Npgsql、JWT Bearer 驗證、內建 Rate Limiter |
| 資料庫 | PostgreSQL（看板存成 `jsonb`）、EF Core Migrations（啟動時自動套用） |
| AI | Google Gemini API（結構化 JSON 輸出） |
| 測試 | xUnit + `WebApplicationFactory` 整合測試、Testcontainers（真的 PostgreSQL）、Vitest |
| 雲端 | Google Cloud Run、Cloud SQL for PostgreSQL、Secret Manager、Artifact Registry |
| 基礎建設 | Terraform（state 存在 GCS） |
| CI/CD | GitHub Actions + Workload Identity Federation（不存任何金鑰） |

### 後端設計重點

- **多租戶**：註冊時建立租戶，JWT 帶 `tenant_id`。EF Core 全域查詢過濾器自動依租戶過濾，沒有租戶時查不到任何資料（fail closed），`SaveChanges` 也會拒絕寫入其他租戶的資料。
- **驗證**：JWT（HS256、8 小時）；密碼用 PBKDF2-SHA256（210,000 次）並以固定時間比對。
- **防濫用**：登入與註冊每個 IP 每分鐘 10 次。
- **並行啟動**：Cloud Run 可能同時啟動多個實例，初始化時用 PostgreSQL advisory lock 避免重複寫入。

---

## 專案結構

```text
├── frontend/                 # React SPA（建置後由後端提供靜態檔）
│   └── src/
│       ├── components/       # KanbanBoard、ChatSidebar、LoginForm …
│       └── lib/api.ts        # API 呼叫、JWT 儲存、401 處理
├── backend/
│   ├── src/KanbanStudio.Api/
│   │   ├── Controllers/      # Auth、Kanban、Chat、Health
│   │   ├── Auth/             # JWT 簽發、流量限制
│   │   ├── Tenancy/          # 從 JWT 取得目前租戶
│   │   ├── Data/             # DbContext、Entities、Repositories、Migrations
│   │   └── Services/         # GeminiChatService（AI）
│   └── tests/                # xUnit 整合測試（Testcontainers）
├── infra/terraform/          # GCP 資源
├── .github/workflows/        # CI/CD
├── docs/                     # 規劃、部署紀錄、CI/CD 說明
├── Dockerfile                # 多階段建置：前端 + 後端打包成一個映像檔
└── docker-compose.yml        # 本機：App + PostgreSQL
```

---

## 本機執行

需要 Docker Desktop。

```powershell
Copy-Item .env.example .env
```

在 `.env` 填入 `GEMINI_API_KEY`（沒有的話，AI 助理以外的功能仍可使用），然後啟動：

```powershell
docker compose up -d --build
```

打開 http://localhost:8000 ，註冊新帳號或以訪客身分試用。這裡用的是正式環境設定，不會建立預設帳號；預設帳號 `user` / `password` 只在下面的開發模式建立。

**開發模式**（前後端分開，支援熱重載）。只啟動資料庫，後端跑在 8000 port，Vite 會把 `/api` 轉給它：

```powershell
docker compose up -d db
```

```powershell
dotnet run --project backend/src/KanbanStudio.Api --urls http://localhost:8000
```

```powershell
cd frontend; npm install; npm run dev
```

**測試**（後端測試會用 Testcontainers 啟動 PostgreSQL，需要 Docker）：

```powershell
dotnet test backend/KanbanStudio.slnx
```

```powershell
cd frontend; npm test
```

---

## 部署

```mermaid
flowchart LR
    PR["Pull Request"] --> CI["CI：後端測試、前端建置與測試、Docker 建置"]
    CI --> Merge["合併到 main"]
    Merge --> Build["建置映像檔<br/>推到 Artifact Registry"]
    Build --> Deploy["部署到 Cloud Run"]
    Deploy --> Run["Cloud Run<br/>+ Cloud SQL + Secret Manager"]
```

- **自動部署**：PR 合併到 `main` 後，GitHub Actions 建置映像檔（標籤為 commit SHA）並部署到 Cloud Run。GitHub 透過 Workload Identity Federation 換取短期憑證，不存任何 GCP 金鑰。
- **基礎建設**：Cloud Run、Cloud SQL、Secret Manager、Artifact Registry、服務帳號與權限都用 Terraform 管理。機密的值不進 Terraform state。
- **資料庫遷移**：新版啟動時自動套用 EF Core Migrations。
- **單一映像檔**：多階段 Dockerfile 先建置前端，再把靜態檔打包進 .NET 映像檔，前後端同源。

詳細說明：

- [docs/DEPLOY_GCP_LOG.md](docs/DEPLOY_GCP_LOG.md)：從零部署到 GCP 的完整紀錄
- [docs/CICD_TUTORIAL.md](docs/CICD_TUTORIAL.md)：CI/CD 流程與設定
- [infra/terraform/README.md](infra/terraform/README.md)：Terraform 使用方式
- [docs/PLAN.md](docs/PLAN.md)：目前進度、設計決定與後續規劃
