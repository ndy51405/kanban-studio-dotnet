# Kanban Studio 規劃與進度（`PLAN.md`）

本文件合併了原本的雲端部署計畫（`PLAN_CLOUD.md`）和企業化計畫（`PLAN_ENTERPRISE.md`），並更新到 2026-12-29 的狀態。原始版本可以在 git 歷史中找到。

- 實際部署的逐步紀錄：[DEPLOY_GCP_LOG.md](DEPLOY_GCP_LOG.md)
- CI/CD 設定：[CICD_TUTORIAL.md](CICD_TUTORIAL.md)
- IAM 權限教學：[IAM_TUTORIAL.md](IAM_TUTORIAL.md)
- 資料庫搬遷與正規化計畫：[DB_MIGRATION_PLAN.md](DB_MIGRATION_PLAN.md)
- 基礎建設（Terraform）：[infra/terraform/README.md](../infra/terraform/README.md)

狀態標示：✅ 完成　🟡 部分完成　❌ 未開始

---

## 1. 現況架構

```mermaid
flowchart LR
    User["瀏覽器<br/>React SPA"] -->|"HTTPS + JWT"| CR["Cloud Run：kanban-studio<br/>ASP.NET Core 10 API + 前端靜態檔<br/>0～3 個實例"]
    CR -->|"EF Core（依租戶過濾）<br/>Unix socket"| SQL[("Cloud SQL：kanban-pg<br/>PostgreSQL 18")]
    CR -->|"HTTPS"| Gemini["Gemini API"]
    SM["Secret Manager<br/>DB 連線字串、Gemini 金鑰、<br/>初始密碼、JWT 簽章金鑰"] -.注入環境變數.-> CR
    GH["GitHub Actions"] -->|"Workload Identity Federation<br/>建置、推送、部署"| AR["Artifact Registry"]
    AR -.映像檔.-> CR
    TF["Terraform<br/>state 在 GCS"] -.管理.-> CR & SQL & SM & AR
```

| 層 | 現況 |
| :--- | :--- |
| 前端 | React 19 + Vite + TypeScript + Tailwind CSS 4，`@dnd-kit` 拖放，Vitest 測試；四個主題（語意 token）與中／英介面 |
| 後端 | ASP.NET Core 10 Web API（Controllers），EF Core 10 + Npgsql，xUnit + Testcontainers 測試 |
| 資料 | PostgreSQL；`tenants`、`users`、`boards`、`board_columns`、`cards`、`ai_usage`，以及還沒有使用的 `chat_sessions`、`chat_messages`；欄位與卡片各存成一列；EF Core Migrations 在啟動時套用 |
| 驗證 | JWT（HS256、8 小時）；密碼 PBKDF2-SHA256；註冊或以訪客進入時自動建立一個租戶 |
| 多租戶 | token 帶 `tenant_id`，EF Core 全域查詢過濾器依租戶過濾，沒有租戶時查不到任何資料（fail closed） |
| AI | Gemini（`gemini-3.5-flash-lite`，忙碌時先重試再改用 `gemini-3.8-flash`），結構化 JSON 輸出；每日額度、輸出驗證、可復原上一次 AI 修改 |
| 部署 | Cloud Run（公開，IAP 可選）、Cloud SQL `kanban-pg`（Enterprise、`db-f1-micro`、每日備份與 PITR）、Secret Manager、Artifact Registry；Terraform 管理 |
| CI/CD | GitHub Actions：PR 跑前後端測試與 Docker 建置；合併到 `main` 自動部署 |

---

## 2. 進度總覽

| 優先 | 主題 | 狀態 | 剩下的工作 |
| :--- | :--- | :--- | :--- |
| P0 | 驗證與授權 | ✅ | 已加上訪客登入；剩 refresh token、OIDC/SSO（選用） |
| P0 | 密碼與預設帳號 | ✅ | 正式環境不再建立 `user`；已經存在的 `user` 帳號要手動刪除或改密碼 |
| P0 | CORS、流量限制 | ✅ | — |
| P0 | 安全標頭、容器以非 root 執行 | ✅ | — |
| P0 | Cloud SQL 搬離試用機（約 2027-01-08 到期） | 🟡 | 正式環境已在 2026-12-26 切換到 `kanban-pg`；還原演練已通過；程式碼已合併；剩下清除匯出檔、等試用機到期，見 4.1 |
| P0 | 費用控管 | ❌ | 帳單預算警示與 Gemini 用量上限，見 4.1 |
| P1 | EF Core + PostgreSQL + Migrations | ✅ | — |
| P1 | 正規化資料表、細粒度 API、樂觀鎖 | ✅ | 四次發版（R1～R4）已在 2026-12-29 全部上線，見 3.9；保存對話見 4.3，多張看板見 4.4 |
| P2 | AI 治理（function calling、韌性、配額） | 🟡 | 已有每日額度、輸出驗證、復原、對話歷史上限、prompt injection 防護、重試與備援模型；缺 function calling、斷路器、串流、token 用量，見 4.3 |
| P2 | 多租戶與協作 | 🟡 | 已做租戶隔離（含訪客租戶）；缺成員、RBAC、稽核、即時同步，見 4.4 |
| P3 | 可觀測性與錯誤處理 | 🟡 | AI 錯誤已不外洩；資料庫已有自動備份；缺 ProblemDetails、健康檢查、告警，見 4.5 |
| P3 | 前端品質 | ❌ | 多語系已在 4.8 完成；其餘見 4.6 |
| P3 | CI/CD 與多環境 | 🟡 | 已自動部署；缺 E2E、安全掃描、staging、canary，見 4.7 |
| P3 | 基礎建設即程式碼 | ✅ | 單一環境；CI 尚未跑 `terraform plan` |
| — | 主題、多語系、訪客登入 | ✅ | PR 1～6 都已完成，見 3.7 |

---

## 3. 已完成

### 3.1 雲端部署（原 PLAN_CLOUD 第 3～5 節）

- 資料庫從 SQLite 改成 PostgreSQL。本機用 `docker compose` 的 PostgreSQL，測試用 Testcontainers，正式環境用 Cloud SQL。
- 單一容器映像檔：多階段 Dockerfile 把前端打包進 .NET 映像檔，監聽 `8000`。
- GCP：Artifact Registry、Cloud SQL、Secret Manager、專用服務帳號 `kanban-run`、Cloud Run。
- 多個實例同時啟動時，用 `pg_advisory_lock` 確保只有一個在寫入預設資料。
- 預設帳號 `user` 只在開發環境建立（密碼預設 `password`，可用 `INITIAL_ADMIN_PASSWORD` 改）；其他環境啟動時不建立任何帳號，展示帳號改用註冊建立。CORS 只在開發環境啟用。

### 3.2 安全與身分（原 PLAN_ENTERPRISE P0）

- `POST /api/auth/login`、`POST /api/auth/register` 簽發 JWT；看板與 AI 的 API 都加上 `[Authorize]`。
- 簽章金鑰來自 `Jwt__SigningKey`（Secret Manager 的 `jwt-signing-key`），正式環境沒有就拒絕啟動。
- 密碼改用 PBKDF2-SHA256（210,000 次、16 bytes salt），固定時間比對；舊的 SHA-256 雜湊仍可驗證。
- 流量限制：登入與註冊每個 IP 每分鐘 10 次；AI 對話每個租戶每分鐘 10 次、每個 IP 每分鐘 30 次。只信任 Cloud Run 前端加上的最後一個 `X-Forwarded-For`。
- 前端送出 `Authorization: Bearer`，收到 401 自動回到登入頁；開發用的一鍵填入帳號只在開發環境顯示。

### 3.3 資料層（原 PLAN_ENTERPRISE P1 第 4 項的前半）

- EF Core + Npgsql，Repository 模式。
- EF Core Migrations：`InitialCreate`、`AddTenants`、`AddAiUsageAndUndo`、`AddUserPreferences`、`AddGuestUsers`、`AddBoardTables`、`BackfillBoardTables`、`MakeBoardJsonNullable`、`DropBoardJson`，啟動時自動套用；`AddTenants` 會替既有使用者回填租戶。
- 看板輸入驗證（`BoardValidator`、`BoardLimits`）：欄位最多 10 個、卡片最多 200 張，ID、欄位名稱、卡片標題與內容都有長度上限，欄位與卡片的對應必須正確；單一卡片或欄位的請求上限 64 KB。

### 3.4 多租戶（原 PLAN_ENTERPRISE P2 第 8 項的最小版本）

- `tenants` 資料表；`users`、`boards` 都有 `tenant_id`，每個租戶一張看板。
- 註冊時建立新租戶和一份範例看板，不同帳號的資料完全隔離。
- 全域查詢過濾器沒有租戶時查不到資料，`SaveChanges` 拒絕寫入其他租戶的資料。
- `POST /api/kanban/reset` 和「Reset to sample」按鈕：只重置自己租戶的看板。

### 3.5 CI/CD 與基礎建設（原 PLAN_CLOUD 第 8 節的階段 1～3）

- GitHub Actions：PR 跑後端測試、前端建置與測試、Docker 建置；合併到 `main` 後建置映像檔（標籤為 commit SHA）並部署到 Cloud Run。
- GitHub 透過 Workload Identity Federation 取得 GCP 憑證，不存任何金鑰；只接受 `main` 分支。
- Terraform 管理所有 GCP 資源，state 存在 GCS；secret 的值不進 Terraform。
- IAP 改為可選（`iap_enabled`，預設關閉），網站公開，由 App 自己的 JWT 登入保護。

### 3.6 防止 AI 對話被濫用（KD-16～KD-21）

- 每日額度記在 `ai_usage` 表，所有執行個體共用：每個租戶每天 50 次（訪客 10 次），全站每天 1000 次；請求一被允許就扣額度，只有 AI 忙碌（API 回傳 503）時，後端才退還這一次。
- 訊息最多 2000 字；對話歷史最多 20 則、合計 10000 字；`POST /api/chat` 請求上限 64 KB。
- AI 改過的看板先經過 `BoardValidator` 驗證才儲存，不合格就不存並告知使用者；`POST /api/kanban/undo-ai` 可以還原上一次 AI 修改。
- Gemini 金鑰改用 `x-goog-api-key` 標頭；系統指令把卡片內容標成資料而不是指令，並限制輸出 token 數。
- 前端顯示今日剩餘額度、字數上限與還原按鈕。

### 3.7 主題、多語系與訪客登入（4.8 的 PR 1～6）

- 主題架構（語意 token、註冊表、對比測試）和四個主題：預設、摺紙、太空、森林。
- 中／英型別字典、置頂導覽列、偏好設定存在伺服器（`PUT /api/me/preferences`）。
- 訪客登入、儲存為正式帳號、訪客登出前確認（ADR 0005）。
- 另外修正：卡片拖不進空欄位的問題（拖放目標改由指標位置決定，見 `frontend/src/lib/collision.ts`）。
- 介面名稱後來有調整：導覽列品牌改成「Andy's Side Project」，看板大標題改成「AI-Powered Kanban」。
- 使用者清空欄位名稱時，前端會顯示錯誤並還原成上次儲存的名稱，不會把不合格的看板送到後端。

### 3.8 資料庫搬離試用機（2026-12-26 切換）

- Terraform 建立了新的執行個體 `kanban-pg`：Enterprise、`db-f1-micro`、PostgreSQL 18、10 GB SSD。執行個體（instance）是一台資料庫伺服器。
- `kanban-pg` 每天自動備份並開啟 PITR，自動備份已經成功執行過。PITR（Point-in-Time Recovery）是把資料庫還原到過去某個時間點的功能。
- 資料用 `pg_dump` / `pg_restore` 從試用機 `kanban-db` 搬到 `kanban-pg`，切換後的登入、寫入、訪客登入與 AI 對話都已驗證。
- Terraform 的變數 `db_conn_version` 固定 Cloud Run 使用的連線字串版本，目前是 `2`。連線字串（connection string）是 App 連線資料庫所需的主機、帳號與密碼。
- Cloud Run 已經移除試用機的掛載，連線字串的版本 `1` 已經停用，Terraform 也不再管理試用機。因此只改 `db_conn_version` 已經無法退回試用機。
- 完整步驟見 [DB_MIGRATION_PLAN.md](DB_MIGRATION_PLAN.md) 第 1～4 節。

### 3.9 看板正規化、細粒度 API 與樂觀鎖（2026-12-29 上線）

- 看板內容從 `boards.board_json` 移到 `board_columns` 和 `cards` 兩張表。我們分四次發版（R1～R4）完成，R4 已經刪除 `board_json`。
- 前端每次只修改一張卡片或一個欄位（`/api/boards/{boardId}/...`），不再覆寫整張看板。`PUT /api/kanban` 已經移除。
- 後端用樂觀鎖防止互相覆寫：修改根據的版本過期時，後端回 `409 Conflict` 並附上最新內容。樂觀鎖（optimistic locking）是儲存時才檢查資料有沒有被別人改過的做法。
- API 已經支援優先度、負責人、到期日、WIP 上限和新增欄位，但畫面還沒有這些功能。
- 正式環境只能回滾到 R3。完整紀錄見 [DB_MIGRATION_PLAN.md](DB_MIGRATION_PLAN.md) 第 5～8 節。

---

## 4. 待辦事項

### 4.1 P0：上線前與費用（最優先）

- [x] Cloud SQL 搬離試用機：正式環境已經改用 `kanban-pg`（見 3.8）。
- [ ] 搬遷的收尾：
  - [x] 把 `feat/db-migration-a2` 分支合併到 `main`，包含 Terraform 修改（2026-12-27，[PR 18](https://github.com/ndy51405/kanban-studio-dotnet/pull/18)）。
  - [x] 完成還原演練：我們在 2026-12-27 把自動備份還原到演練用的執行個體 `kanban-drill`，資料核對正確，全程約 21 分鐘，`kanban-drill` 已經刪除。紀錄見 [DB_MIGRATION_PLAN.md](DB_MIGRATION_PLAN.md) 階段 D 第 7 項。
  - [ ] 清空資源回收筒裡的 `kanban.dump` 和 `rehearsal.dump`。這些檔案是資料庫的匯出檔，含有使用者資料，已經從本機 `kanban-migration` 資料夾移到資源回收筒。
  - [ ] 試用機 `kanban-db` 放著到期（約 2027-01-08），不要升級成付費。
- [ ] 設定帳單預算警示（例如每月 US$30，50%／90%／100% 通知）與 Gemini 金鑰的用量上限。
- [x] Gemini API 金鑰從網址參數 `?key=` 改成 `x-goog-api-key` 標頭，避免出現在日誌中。
- [x] 安全標頭：`Strict-Transport-Security`、`Content-Security-Policy`、`X-Content-Type-Options: nosniff`、`X-Frame-Options: DENY`。另外加了 `Referrer-Policy`；HSTS 只在非開發環境的 HTTPS 請求送出（`Security/SecurityHeaders.cs`）。
- [x] Dockerfile 的執行階段改用非 root 使用者（`USER $APP_UID`）。
- [x] 正式環境不再自動建立 `user` 帳號（展示帳號改用註冊建立）。已經建立的 `user` 帳號不會被刪除。
- [ ] （選用）refresh token 輪替；OIDC/SSO（Entra ID、Google、Auth0）。

### 4.2 P1：資料模型、API 與並行

這一節的工作已經在 2026-12-29 全部上線，成果見 3.9。使用者同時操作時，後寫的不會再蓋掉先寫的（lost update）。AI 修改看板是例外，它仍然覆寫整張看板，見 4.3。

- [x] 把 `board_json` 拆成正規化的資料表：`Boards`（資料庫允許每個租戶有多張，App 仍只支援一張）、`Columns`（`Position`、`WipLimit`）、`Cards`（`Position`、`Priority`、`AssigneeId`、`DueDate`）、`ChatSessions` / `ChatMessages`。用 expand／contract 的方式分四次發版，ER model 與 SQL 見 [DB_MIGRATION_PLAN.md](DB_MIGRATION_PLAN.md) 第 5～7 節。`ChatSessions` / `ChatMessages` 只建立了資料表，保存對話的功能見 4.3。
- [x] 細粒度 API：`POST /api/boards/{boardId}/cards`、`PATCH .../cards/{cardId}`、`POST .../cards/{cardId}/move`（fractional index 排序）、`DELETE .../cards/{cardId}`、欄位的新增與修改。
- [x] 樂觀鎖：用 PostgreSQL 的 `xmin` 當 row version，搭配 `ETag` / `If-Match`，過期的更新回 `409 Conflict`。
- [x] 輸入驗證：標題與內容長度上限、欄位 ID 正確、請求大小上限。沒有用 FluentValidation，而是自己寫的 `BoardValidator`（見 3.3）。

### 4.3 P2：AI 治理與可靠性

目前 AI 修改看板的方式是要求模型回傳**整份**看板，再整份覆寫。看板變大時既慢又耗 token，模型漏掉卡片就會造成資料遺失。

- [ ] 改用 **Gemini function calling**：`create_card`、`update_card`、`move_card`、`delete_card`（需使用者確認或軟刪除）、`rename_column`。在交易中逐一執行並驗證，模型不可能誤刪無關的卡片。
- [x] 後端用 `Microsoft.Extensions.Http.Resilience`（.NET 官方的 HTTP 韌性套件）處理 Gemini 暫時過載，設定在 `GeminiResilience.cs`：
  - 後端遇到 429、5xx 或連線失敗時，對同一個模型最多重試 2 次，重試之間用指數退避（每次等待時間加倍）加 jitter（隨機誤差，避免大家同時重試）。
  - 每個模型（含重試）最多用 25 秒；主要模型仍失敗或太慢時，後端改用備援模型 `gemini-3.8-flash`。整個請求最多 45 秒。
  - 兩個模型都失敗時，API 回傳 503，前端依介面語言顯示「AI 忙碌中，請稍後再試」。其他 AI 錯誤仍回傳 500。
- [ ] 後端加上斷路器（連續失敗時暫停呼叫 Gemini 一段時間，直接回覆忙碌）。
- [ ] Server-Sent Events 串流回覆。
- [x] 防範 prompt injection（卡片內容加上分隔標記、驗證輸出）。
- [ ] 保存對話紀錄與 token 用量（`PromptTokenCount`、`CandidatesTokenCount`），依租戶計算配額與成本。目前只依「請求次數」計算每日額度（見 3.6），沒有保存對話或 token 數。
- [x] 限制前端送來的對話歷史長度。

### 4.4 P2：多租戶協作與功能深度

- [ ] 租戶成員：邀請其他使用者加入同一個租戶；一個租戶多張看板。
- [ ] RBAC：`WorkspaceAdmin`、`BoardAdmin`、`Member`、`Viewer`。
- [ ] 稽核紀錄（`AuditLogs`）：記錄是誰（使用者或 AI）在什麼時候改了什麼，含前後差異；軟刪除與還原。
- [ ] SignalR 即時同步（多實例時用 Redis backplane）。
- [ ] 卡片欄位：負責人、到期日、優先度、標籤、留言、子任務；搜尋與篩選。

### 4.5 P3：可觀測性與錯誤處理

- [ ] 統一錯誤格式為 RFC 9457 `ProblemDetails`（`AddProblemDetails()`、`UseExceptionHandler()`）。
- [ ] 健康檢查：`/health/live`（行程存活）與 `/health/ready`（資料庫連線與 migration 狀態）；Cloud Run startup probe 改用 HTTP。目前只有 `GET /api/health`，startup probe 仍是 TCP。
- [ ] 結構化日誌與 OpenTelemetry（請求延遲、錯誤率、AI token 用量、資料庫查詢時間）。
- [ ] Cloud Monitoring 告警：Cloud Run 5xx 比率、Cloud SQL CPU、連線數與儲存空間。
- [x] 演練一次 Cloud SQL 備份還原：2026-12-27 已完成，見 4.1。

### 4.6 P3：前端品質

- [ ] TanStack Query：伺服器狀態快取、樂觀更新、失敗時自動復原。
- [ ] Error boundary、錯誤通知（toast）、離線提示。
- [ ] 無障礙（WCAG 2.1 AA）：鍵盤拖放、ARIA live 公告。多語系改在 4.8 處理，不用 i18next（見 ADR 0002）。

### 4.7 P3：CI/CD 與多環境

- [ ] Playwright E2E：註冊、登入、拖放、重置、AI 對話（可以 mock Gemini）。
- [ ] 安全掃描：開啟 Dependabot、CodeQL、Trivy 掃描映像檔；`dotnet list package --vulnerable` 和 `npm audit` 放進 CI；測試覆蓋率門檻。
- [ ] 前端 lint（ESLint）。
- [ ] 部署改用映像檔 digest（build once, deploy many）。
- [ ] Staging 環境（獨立 GCP 專案，或先共用 Cloud SQL 執行個體但用不同的 database 和帳號）。
- [ ] GitHub Environment `production` 加上人工核准（部署 job 已經使用 `production` environment，核准規則要在 GitHub 設定）；canary（先 `--no-traffic --tag=canary`，再 10%，最後 100%）。
- [ ] 基礎建設變更也走 PR：CI 跑 `terraform plan`，合併後才 `apply`；多環境時改成 module 加上各環境的 tfvars。
- [ ] Migration 改成部署前用 Cloud Run Job 執行（見 5.2）。

### 4.8 主題、多語系與訪客登入

決策記錄在 [`docs/adr/0001`～`0005`](adr/)，用語定義在 [`GLOSSARY.md`](../GLOSSARY.md)。樣稿放在 [`docs/design/`](design/)，有 `default-`、`origami-`、`space-`、`forest-` 四個主題，每個主題各有 `login.html` 和 `board.html`。打開樣稿的方式：

- 需要用 HTTP 伺服器打開。直接用瀏覽器開檔案時，腳本不會執行。
- 主題選單可以即時切換四個主題，語系切換也可以使用。
- 網址加 `?lang=en`，可以模擬用英文建立的看板；加 `#chat`，會打開 AI 側欄。

樣稿的檔案結構就是正式程式要用的主題結構：

- `mock.css`：共用的版面，開頭寫著 token 契約。
- `themes/<id>.css`：一個主題一份檔案。
- `themes/assets/`：主題的裝飾圖。
- `mock.js` 裡的 `THEMES`：主題註冊表。

依序拆成六個 PR。PR 2～5 是四個主題，彼此互不依賴，可以平行進行。PR 6 只依賴 PR 1 的導覽列。

#### PR 1：主題架構、導覽列、多語系、Preferences

- [x] 主題架構（ADR 0001）：
  - 建立 `src/themes/`：`registry.ts`（`id`、`labelKey`、`swatch`、`colorScheme`）、`tokens.css`（token 契約，內容以 `docs/design/mock.css` 開頭為準），以及各主題的 CSS。
  - 所有元件的 `var(--navy-dark)` 這類顏色名稱改成語意 token；放在欄位上的文字用 `--on-column`，放在導覽列上的文字用 `--on-nav`。
  - 這個 PR 先把現在的外觀原樣搬成 `themes/default.css`，讓重構前後可以截圖比對，確認外觀沒有改變；新的預設主題設計在 PR 2 才換上。
- [x] 主題測試（Vitest）：
  - 讀取每份 `themes/*.css`，檢查契約裡的 token 都有設定。
  - 計算每一組文字／背景的對比必須大於等於 4.5:1：ink 與 ink-muted 放在 panel、card、field 上，on-nav 放在 nav 上，on-column 與 on-column-muted 放在 column 上，accent-ink 放在 accent 上，link 放在 card 上。
  - 註冊表裡的每個 id 都要有對應的 CSS 檔，每個 CSS 檔也都要出現在註冊表裡。
- [x] 置頂導覽列元件 `AppNav`：
  - 左邊是品牌「Andy's Kanban Studio」。
  - 右邊依序是語系切換（中／EN）、主題選單（選項由註冊表產生），登入後再加上使用者選單（登出）。
  - 使用者選單的按鈕上顯示目前的使用者名稱，Guest 則顯示「訪客」。Guest 的「儲存為正式帳號」只放在這個下拉選單裡，導覽列上不另外放標記或按鈕。
  - 寬度 720px 以下時，語系和主題收進一個按鈕。
  - 登出從看板 header 移到使用者選單。
  - 拿掉看板 header 的「Single Board Kanban」標籤和 AI 側欄的「AI Assistant」標籤，看板大標題維持「Kanban Studio」。
- [x] 型別字典 i18n：
  - 建立 `src/i18n/`：`zh-TW.ts`、`en.ts`、`I18nProvider`、`useT()`。
  - 所有前端字串都換成 `t()`。
  - 第一次進站時，`navigator.language` 開頭是 `zh` 就用中文。
- [x] `ThemeProvider`：
  - 在 `<html>` 設定 `data-theme`；遇到不認得的 id 時改用預設主題。
  - 第一次進站、而且沒有任何設定時，系統是深色模式就用太空主題，否則用預設主題。
- [x] 後端：
  - `Users` 加上 `Theme`、`Locale` 兩個可以是空值的欄位（migration）。
  - 登入和註冊的回應帶上 `preferences`。
  - 新增 `PUT /api/me/preferences`。`theme` 只檢查格式 `^[a-z][a-z0-9-]{1,31}$`，不維護主題清單；`locale` 必須是 `zh-TW` 或 `en`。
  - 前端如何合併本機和伺服器的值，見 ADR 0003。
- [x] `BoardSeed` 加上 `zh-TW` 版本，譯文以 `docs/design/mock.js` 的 `SAMPLE` 為準。註冊和 `POST /api/kanban/reset` 的 body 帶上 `locale`（ADR 0004）。
- [x] 聊天請求帶上 `locale`，系統指令要求 AI 用同一種語言回覆。
- 驗收：
  - 現有測試全部通過。
  - 新增 i18n、preferences API、種子資料語系和主題契約的測試。
  - 截圖比對，確認外觀沒有改變。

#### PR 2：新的預設主題

- [x] 把 `themes/default.css` 換成新設計：淺卡其色底加製圖紙點格，panel 和卡片是暖白色，墨色是深藍 `#13294b`，主要按鈕是深藍底配暖白字，欄位標記是黃銅色加深藍的索引標籤，標題字型 Manrope。
- 驗收：主題測試通過（所有文字對比都在 5.9:1 以上），拖放、編輯、AI 側欄都正常。

#### PR 3：摺紙主題

- [x] `themes/origami.css`：卡其色牛皮紙底加纖維紋理、對角摺痕、卡片右上角的摺角、摺起的橘色紙片標記，圓角 2～6px，標題字型 Bricolage Grotesque。
- [x] 裝飾圖：紙鶴（`origami-crane.svg`）、紙片（`origami-sheets.svg`）。
- 驗收：主題測試通過。

#### PR 4：太空主題

- [x] `themes/space.css`：
  - 藏青色底加靜態星空，少數亮星緩慢閃爍（`prefers-reduced-motion` 時停止）。
  - 卡片用藍灰色 `#2c3d59`，和夜空背景區隔開。
  - 軌道環形的欄位標記，藍綠色主要按鈕配藏青色文字，標題字型 Sora。
  - 不使用彩色光暈陰影。
- [x] 裝飾圖：行星（`space-planet.svg`）、衛星（`space-moon.svg`）。
- 驗收：主題測試通過；`color-scheme: dark` 讓捲軸和表單控制項也變成深色。

#### PR 5：森林主題

- [x] `themes/forest.css`：
  - 綠色分層：越深越遠。最深的松綠是底，往上依序是苔綠色的欄位、地衣色的 panel、樺樹皮色的卡片。
  - 咖啡色用在樹皮色的導覽列和所有文字。
  - 卡片是一角較圓的葉片形狀，帶淡淡的樹皮紋理；欄位標記是兩片蕨葉。
  - 標題字型 Alegreya Sans。
- [x] 裝飾圖：可以水平重複的多層樹林剪影（`forest-treeline.svg`）、葉枝（`forest-leaves.svg`）。
- 驗收：主題測試通過。另外確認新增主題的流程只動到主題 CSS、註冊表和圖檔三個地方，作為 ADR 0001 的實證。

#### PR 6：訪客登入（ADR 0005）

- [x] 後端：
  - `Users` 加 `IsGuest` 欄位（migration）。
  - 新增 `POST /api/auth/guest`（帶 `locale`）：建立 Tenant、User 和 Sample Board。名稱是 `guest-` 加 8 個隨機字元，撞名時重新產生。
  - JWT 加上 `guest` claim。
  - 拒絕 Guest 用密碼登入。
- [x] 新增 `POST /api/auth/upgrade`：只有 Guest 可以呼叫。設定使用者名稱和密碼後，同一列資料轉成正式帳號，並重新發 token。名稱被用掉時回 409。
- [x] 防止濫用：
  - 沿用 `auth` 速率限制。
  - 每個 IP 每天最多建立 20 個訪客（記憶體計數）。
  - Guest 的 AI 每日額度是 10 次（`AiLimits:DailyPerGuestTenant`）。
- [x] 前端：
  - 登入頁加上「以訪客身分試用」按鈕。
  - 使用者選單裡的「儲存為正式帳號」會開啟升級表單。
  - Guest 登出前要先確認。
- 驗收：新增訪客的建立、隔離、升級、速率限制、額度和登出確認的測試；用 `guest-` 開頭的名稱註冊仍然可以成功。

#### 新增主題的步驟（之後的主題都照這個做）

1. 複製 `themes/default.css`，改名為 `themes/<id>.css`，選擇器改成 `[data-theme="<id>"]`，然後填入所有 token。想要特殊效果時，再加上裝飾 CSS 和圖檔。
2. 在 `registry.ts` 加一筆資料，並在 `zh-TW.ts`、`en.ts` 加上主題名稱。
3. 跑測試：token 契約、對比和註冊表的一致性都會自動檢查。

---

## 5. 設計決定與原計畫的差異

### 5.1 EF Core Migrations 取代 DbUp

原計畫用原生 Npgsql 加 DbUp 的 SQL 腳本。後來資料存取改成 EF Core（Repository 模式），所以直接用 EF Core Migrations：模型與 schema 一起演進，`dotnet ef migrations add` 自動產生，還能在 C# 中混寫 SQL（例如 `AddTenants` 的回填）。`dotnet-ef` 是 repo 的本地工具（`dotnet-tools.json`）。

### 5.2 Migration 在啟動時執行，尚未拆成 Job

目前每個實例啟動時呼叫 `MigrateAsync()`。EF Core 會用鎖避免同時遷移，預設資料再加上 advisory lock。這在單一環境、低流量的情況下夠用，但有兩個代價：schema 變更失敗會讓新版服務起不來；啟動時間變長。之後有 staging 或 schema 變更變頻繁時，改成原計畫的做法：同一個映像檔加上 `--migrate` 參數，由 Cloud Run Job 在部署前執行。

### 5.3 「只前進」的一次性例外

原則是 migration 只前進、不回頭，向後相容（expand／contract）。唯一的例外是 `InitialCreate` 開頭的 `DROP TABLE IF EXISTS boards, users`：導入 migration 之前，資料庫是 `EnsureCreated` 建的，沒有遷移紀錄，裡面也只有示範資料，所以直接刪掉重建。之後的 migration 一律遵守原則。

### 5.4 從 IAP 改為公開網站

原計畫先用 IAP 只讓指定的 Google 帳號進入，等 API 有真正的驗證後再公開。JWT 和多租戶完成後，IAP 改成可選（預設關閉），網站公開讓任何人註冊試用，用流量限制和 Gemini 用量上限控制風險。切換步驟見 [DEPLOY_GCP_LOG.md](DEPLOY_GCP_LOG.md) 第 9 段。

### 5.5 多租戶的最小版本

每次註冊建立一個新租戶，租戶裡目前只有一位使用者和一張看板。使用者名稱全域唯一，登入時先找到使用者，再從使用者得到租戶。資料表已經以租戶為單位，之後加入成員邀請、多張看板、RBAC 時不必再搬資料。

### 5.6 Cloud SQL 先用 30 天試用，再搬到小規格

原計畫是 `db-f1-micro`、PostgreSQL 17、開備份。實際部署時用了 Enterprise Plus 的 30 天免費試用（N-8、PostgreSQL 18、沒開備份），並在 2026-12-26 搬到 `kanban-pg`（`db-f1-micro`、PostgreSQL 18、開備份）。採用搬移而不是直接降規格，是因為試用機的設定不能修改，硬碟也不能縮小。

### 5.7 部署方式

原計畫用 bash 或 Cloud Shell 手動部署。實際是先在 Windows PowerShell 手動建立，之後由 Terraform 接管（import），並由 GitHub Actions 自動部署。原計畫的 SQLite 資料搬移沒有做，雲端從空的資料庫開始。

---

## 6. 沿用的原則

- **同一個映像檔、不同的設定**：所有環境差異都由環境變數注入（`ASPNETCORE_ENVIRONMENT`、`ConnectionStrings__Default`、`GEMINI_API_KEY`、`Jwt__SigningKey`）。
- **機密不進版控也不進 Terraform state**：Terraform 只建立 secret 本身，值用 `gcloud secrets versions add` 寫入。
- **Schema 變更向後相容**：部署期間新舊版會同時存在，回滾也會跑回舊版。重新命名欄位要拆成 expand → migrate → contract 三次發版。
- **正式資料不複製到低層環境**：真的需要時，先去識別化。
- **CI 不存放金鑰檔**：一律用 Workload Identity Federation。

---

## 7. 成本估算（每月，粗估）

> 只是數量級參考，實際價格請用 [GCP Pricing Calculator](https://cloud.google.com/products/calculator) 以 `asia-east1` 試算。

| 項目 | 估算 |
| :--- | :--- |
| Cloud SQL `kanban-pg`（`db-f1-micro` + 10 GB SSD + 備份） | 約 US$10～15，主要的固定成本 |
| Cloud SQL 試用機 `kanban-db`（已不使用） | 試用期內免費；**不要升級成付費，否則會以大規格計費** |
| Cloud Run（`min-instances=0`，低流量） | 免費額度內通常接近 0 |
| Cloud Run（`min-instances=1`，避免冷啟動） | 每月約多 US$10～40 |
| Artifact Registry / Secret Manager | 通常不到 US$1 |
| Gemini API | 依用量計費，**務必設定上限** |
| Staging（選用） | 獨立 Cloud SQL 約再加 US$10～15；共用執行個體則幾乎不增加 |

---

## 8. 建議執行順序

1. **搬遷收尾與費用（4.1）**：清除匯出檔、預算警示、Gemini 上限。
2. **可觀測性（4.5）**：ProblemDetails、健康檢查、告警。工作量小，效益高。
3. **AI 改用 function calling（4.3）**：消除 AI 覆寫整份看板造成資料遺失的風險。資料正規化與細粒度 API（4.2）已經完成，function calling 可以直接使用。
4. **協作（4.4）**：成員、RBAC、稽核、即時同步。
5. **多環境與發布流程（4.7）**：staging、人工核准、canary、migration Job、E2E 與安全掃描。
