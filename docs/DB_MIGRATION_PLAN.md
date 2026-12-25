# 資料庫遷移計畫（`DB_MIGRATION.md`）

這份計畫包含兩件互相獨立的工作，**先搬家，再改 schema**：

1. **搬遷（第 1～4 節）**：另建 Cloud SQL Enterprise `db-f1-micro`，把資料從試用執行個體 `kanban-db` 搬過去。**要在 2027-01-08 之前完成**，建議最晚 1 月 3 日切換。
2. **正規化（第 5～8 節）**：[PLAN.md](PLAN.md) 4.2 P1 的 schema migration，把 `board_json` 拆成資料表，分四次發版。沒有期限，等新資料庫穩定並有備份之後再開始。

> 狀態：規劃中，尚未執行。Terraform、程式碼和線上資料庫都還沒有改。
>
> 試用到期日來自 [DEPLOY_GCP_LOG.md](DEPLOY_GCP_LOG.md) 的紀錄，動手前請先在主控台確認實際日期。

---

## 1. 搬遷決定

### 為什麼不能直接降規格

PLAN.md 原本寫在 `database.tf` 改成 `db-f1-micro`，這個做法行不通：

- 試用執行個體的設定[不能修改](https://docs.cloud.google.com/sql/docs/postgres/free-trial-instance)，要先升級成付費。
- 硬碟[只能加大](https://docs.cloud.google.com/sql/docs/postgres/instance-settings)，試用機的 100 GB 縮不回 10 GB。

試用到期後，執行個體會停止服務，資料免費保留 90 天，之後刪除。試用機也不支援備份與還原，所以現在的資料沒有任何備份。

### 新執行個體的規格

| 項目 | 現在 `kanban-db` | 新的 `kanban-pg` |
| :--- | :--- | :--- |
| 版本 / 規格 | Enterprise Plus、8 vCPU / 64 GB | **Enterprise**、`db-f1-micro`（共用 vCPU / 0.6 GB） |
| PostgreSQL | 18 | 18（同版本，不混入大版本升級） |
| 硬碟 | 100 GB SSD | 10 GB SSD，自動擴充，上限 20 GB |
| 備份 / PITR | 無 | 每日備份保留 7 份，PITR 7 天（Enterprise 的[上限](https://docs.cloud.google.com/sql/docs/postgres/editions-intro)） |
| 每月費用 | 試用期內免費 | 約 US$10～15（主機約 8，加上硬碟與備份） |

- PostgreSQL 16 以上預設會建成 Enterprise Plus，所以 `edition` 一定要明寫。
- Google 不建議共用核心用在正式環境，也不提供 SLA。這個 side project 可以接受；記憶體或連線不夠時，改 `tier` 成 `db-g1-small`（約 US$26）再 apply，會重新啟動一次，不必再搬家。
  - **共用核心（Shared-core）** 指與同台實體主機上的其他租戶共享 CPU 資源，效能可能受鄰居負載影響；**不提供 SLA** 表示 Google 不保證月度可用性，若因底層維護或資源競爭短暫中斷也不負賠償責任。

### 連線數

`db-f1-micro` 的 `max_connections` 預設是 [25](https://docs.cloud.google.com/sql/docs/postgres/flags)。部署切換期間，Cloud Run 服務的新舊 revision（修訂版本）會同時存在，最多 3 + 3 個 instance：

| 每個 instance 的 `Maximum Pool Size` | 部署時最多連線 | 結果 |
| :--- | :--- | :--- |
| 5（現在） | 30 | 超過 25 |
| **3（新連線字串）** | **18** | 留 7 條給 proxy 與系統連線 |

### 搬遷方式：停寫後 `pg_dump` / `pg_restore`

| 方式 | 說明 | 決定 | 原因 |
| :--- | :--- | :--- | :--- |
| `pg_dump` 經 Cloud SQL Auth Proxy | 本機透過 Auth Proxy 加密通道，用 PostgreSQL 原生工具匯出與還原 | **採用** | 只需要一般的 SQL 連線，不依賴試用機的管理功能；資料很小，停寫約 10 分鐘 |
| `gcloud sql export` / `import` | 透過 Cloud SQL 託管功能，先匯出至 GCS bucket 再匯入新執行個體 | 備案 | 要另建 bucket 和權限；文件沒有說明試用機是否支援 |
| Database Migration Service | GCP 全託管搬遷服務，透過持續資料複寫實現接近零停機切換 | 不用 | 為了接近零停機，要設定複寫，對這個規模太重 |

---

## 2. 搬遷流程

```mermaid
sequenceDiagram
    actor A as Andy
    participant R as Cloud Run
    participant O as kanban-db（試用）
    participant N as kanban-pg（新）
    Note over A,N: 準備，不影響服務
    A->>N: Terraform 建立執行個體與資料庫
    A->>R: 固定 secret 版本，同時掛載兩個 socket
    A->>N: 預演搬遷並核對
    Note over A,N: 停寫視窗，約 10 分鐘
    A->>O: 設成唯讀，中斷既有連線
    A->>O: pg_dump
    A->>N: pg_restore，核對筆數與雜湊
    A->>R: 切換 secret 版本（新 revision）
    R->>N: 讀寫新資料庫
    Note over A,N: 觀察 7 天，再清理試用機
```

建議時程：

| 日期 | 工作 |
| :--- | :--- |
| 12/26～12/28 | 階段 A：建立新執行個體、固定 secret 版本 |
| 12/29～12/31 | 階段 B：預演 |
| 最晚 1/3 | 階段 C：正式切換，保留 5 天緩衝 |
| 切換後 7 天 | 階段 D：清理 |

---

## 3. 搬遷步驟

指令都在 **Windows PowerShell** 執行。需要 Docker Desktop（用 `postgres:18` 映像檔裡的 `pg_dump`，版本必須不低於伺服器）和 [Cloud SQL Auth Proxy](https://docs.cloud.google.com/sql/docs/postgres/sql-proxy)。

### 階段 A：建立新執行個體（不影響服務）

**A1. 查出目前的 secret 版本**，以下假設是 `1`：

```powershell
gcloud secrets versions list kanban-db-conn --project=kanban-prod-517109
```

**A2. 修改 Terraform。**

`database.tf` 新增（原本的 `main` 先保留）：

```hcl
resource "google_sql_database_instance" "pg" {
  name                = "kanban-pg"
  region              = var.region
  database_version    = "POSTGRES_18"
  deletion_protection = true

  settings {
    edition                     = "ENTERPRISE"
    tier                        = "db-f1-micro"
    availability_type           = "ZONAL"
    disk_type                   = "PD_SSD"
    disk_size                   = 10
    disk_autoresize             = true
    disk_autoresize_limit       = 20
    deletion_protection_enabled = true

    backup_configuration {
      enabled                        = true
      start_time                     = "18:00" # UTC，台灣時間 02:00
      point_in_time_recovery_enabled = true
      transaction_log_retention_days = 7

      backup_retention_settings {
        retained_backups = 7
        retention_unit   = "COUNT"
      }
    }

    ip_configuration {
      ipv4_enabled = true # 沒有授權任何網段，只能經由 Auth Proxy 或 Cloud Run 連線
      ssl_mode     = "ENCRYPTED_ONLY"
    }
  }

  lifecycle {
    prevent_destroy = true
    # 自動擴充之後，不要讓 Terraform 嘗試縮小硬碟
    ignore_changes = [settings[0].disk_size]
  }
}

resource "google_sql_database" "pg_kanban" {
  name     = "kanban"
  instance = google_sql_database_instance.pg.name
}
```

`variables.tf` 新增：

```hcl
variable "db_conn_version" {
  description = "Version of the kanban-db-conn secret the service uses. Changing it switches databases."
  type        = string
  default     = "1"
}
```

`run.tf` 修改兩處：

```hcl
      cloud_sql_instance {
        instances = [
          google_sql_database_instance.main.connection_name,
          google_sql_database_instance.pg.connection_name,
        ]
      }
```

```hcl
              version = env.key == "ConnectionStrings__Default" ? var.db_conn_version : "latest"
```

> **一定要先固定版本，才能新增 secret 版本。** 現在用的是 `latest`，而環境變數在[每個 instance 啟動時](https://docs.cloud.google.com/run/docs/configuring/secrets)才讀取。沒有固定的話，一新增版本，下次冷啟動就會連到還沒有資料的新資料庫。

**A3. 套用。** plan 應該是新增 2 個、修改 1 個（Cloud Run）、刪除 0 個；`kanban-db` 不能有任何變動：

```powershell
cd C:\Users\ndy51\projects\kanban-studio-dotnet\infra\terraform
$env:GOOGLE_OAUTH_ACCESS_TOKEN = gcloud auth print-access-token
terraform plan "-out=tf.plan"
terraform apply tf.plan
```

**A4. 建立 `kanban` 帳號與新連線字串**（同一個視窗執行，密碼不會顯示）：

```powershell
$b = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); $NewPw = ($b | ForEach-Object { $_.ToString('x2') }) -join ''
gcloud sql users create kanban --instance=kanban-pg --password=$NewPw --project=kanban-prod-517109
$f = New-TemporaryFile; [IO.File]::WriteAllText($f.FullName, "Host=/cloudsql/kanban-prod-517109:asia-east1:kanban-pg;Database=kanban;Username=kanban;Password=$NewPw;Maximum Pool Size=3")
gcloud secrets versions add kanban-db-conn --data-file="$($f.FullName)" --project=kanban-prod-517109
Remove-Item $f; Remove-Variable NewPw, b
```

記下新版本號，以下假設是 `2`。

### 階段 B：預演（不影響服務）

**B1. 開啟 proxy**，另開一個視窗並保持執行：

```powershell
.\cloud-sql-proxy.exe --gcloud-auth "kanban-prod-517109:asia-east1:kanban-db?port=6543" "kanban-prod-517109:asia-east1:kanban-pg?port=6544"
```

**B2. 準備變數與工作目錄。** 在 repo 之外的目錄執行，備份檔含有使用者資料，不能 commit：

```powershell
mkdir $HOME\kanban-migration -Force; cd $HOME\kanban-migration
function Get-Pw($v) { [regex]::Match((gcloud secrets versions access $v --secret=kanban-db-conn --project=kanban-prod-517109), 'Password=([^;]+)').Groups[1].Value }
$OldPw = Get-Pw 1; $NewPw = Get-Pw 2
$Old = "-h","host.docker.internal","-p","6543","-U","kanban"
$New = "-h","host.docker.internal","-p","6544","-U","kanban"
function Invoke-Pg { $env:PGPASSWORD = $args[0]; $rest = $args[1..($args.Count - 1)]; docker run --rm -e PGPASSWORD -v "${PWD}:/w" -w /w postgres:18 @rest }
```

把附錄 A 存成 `verify.sql`、附錄 B 存成 `preflight.sql`（UTF-8），放在這個目錄。

**B3. 搬到預演用的資料庫：**

```powershell
gcloud sql databases create kanban_rehearsal --instance=kanban-pg --project=kanban-prod-517109
Invoke-Pg $OldPw pg_dump @Old -d kanban -Fc --no-owner --no-acl -t 'public.*' -f rehearsal.dump
Invoke-Pg $NewPw pg_restore @New -d kanban_rehearsal --no-owner --no-acl --exit-on-error --single-transaction rehearsal.dump
Invoke-Pg $OldPw psql @Old -d kanban -f verify.sql
Invoke-Pg $NewPw psql @New -d kanban_rehearsal -f verify.sql
```

- 用 `kanban` 帳號還原，資料表的擁有者才會是 `kanban`。App 用這個帳號在啟動時跑 migration，不是擁有者就不能改 schema。
- 用 `-t 'public.*'` 而不是 `-n public`：後者會多出 `CREATE SCHEMA public`，還原時失敗。

**B4. 順便檢查看板資料是否能正規化**（第 7 節會用到），所有數字都應該是 0：

```powershell
Invoke-Pg $NewPw psql @New -d kanban_rehearsal -f preflight.sql
```

**B5. 刪除預演資料庫**，並記下 B3 花的時間：

```powershell
gcloud sql databases delete kanban_rehearsal --instance=kanban-pg --project=kanban-prod-517109
```

### 階段 C：正式切換（停寫約 10 分鐘）

開始前確認沒有正在執行的 CI 部署，切換期間也不要合併 PR。

**C1. 停止寫入。** 舊資料庫設成唯讀，再中斷既有連線讓設定生效：

```powershell
Invoke-Pg $OldPw psql @Old -d kanban -c "ALTER DATABASE kanban SET default_transaction_read_only = on"
Invoke-Pg $OldPw psql @Old -d kanban -c "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = 'kanban' AND usename = 'kanban' AND pid <> pg_backend_pid()"
```

這段期間可以看看板，但儲存、註冊、訪客登入和 AI 對話都會失敗。冷啟動也可能失敗，因為 App 啟動時會執行 migration 檢查。

**C2. 搬移並核對。** 兩次 `verify.sql` 的輸出必須完全相同，否則停止並回滾：

```powershell
Invoke-Pg $OldPw pg_dump @Old -d kanban -Fc --no-owner --no-acl -t 'public.*' -f kanban.dump
Invoke-Pg $NewPw pg_restore @New -d kanban --no-owner --no-acl --exit-on-error --single-transaction kanban.dump
Invoke-Pg $OldPw psql @Old -d kanban -f verify.sql
Invoke-Pg $NewPw psql @New -d kanban -f verify.sql
```

**C3. 切換。** 把 `variables.tf` 的 `db_conn_version` 預設值改成 `"2"`，plan 只能有 Cloud Run 一項修改：

```powershell
cd C:\Users\ndy51\projects\kanban-studio-dotnet\infra\terraform
$env:GOOGLE_OAUTH_ACCESS_TOKEN = gcloud auth print-access-token
terraform plan "-out=tf.plan"
terraform apply tf.plan
```

**C4. 驗證：**

- [ ] 用既有帳號登入，看到原本的看板。
- [ ] 移動一張卡片，重新整理後還在。
- [ ] 訪客登入成功（證明 identity 序列有正確搬移）。
- [ ] AI 對話成功，剩餘次數有減少。
- [ ] Cloud Run 日誌沒有資料庫錯誤。
- [ ] 主控台的 `kanban-pg` 有連線；手動建立一次備份：

```powershell
gcloud sql backups create --instance=kanban-pg --project=kanban-prod-517109
```

### 階段 D：清理（切換後觀察 7 天）

1. 把這次的 Terraform 修改 commit。
2. `kanban` 帳號納入 Terraform：在 `database.tf` 新增指向 `kanban-pg` 的 `google_sql_user`，沿用 `ignore_changes = [password]`，並用 `import` 區塊匯入 `kanban-prod-517109/kanban-pg/kanban`。
3. 從 `run.tf` 的 `instances` 拿掉 `main`，apply。
4. 用 `terraform state rm` 移除舊的 `google_sql_database_instance.main`、`google_sql_database.kanban`、`google_sql_user.kanban`，再刪掉對應的程式碼。
5. 試用機放著到期，不要升級。它會停止服務，90 天後刪除，期間可以當最後的保險。
6. 停用 secret 的舊版本，刪除本機的 `*.dump`，更新 PLAN.md 4.1 與 5.6。
7. 演練一次備份還原（PLAN.md 4.5）。

---

## 4. 搬遷的回滾與風險

**回滾**：`db_conn_version` 改回 `"1"` 並 apply，再解除舊資料庫的唯讀。資料庫本身是唯讀，所以要先讓這個連線可以寫入：

```powershell
Invoke-Pg $OldPw psql @Old -d kanban -c "SET default_transaction_read_only = off" -c "ALTER DATABASE kanban RESET default_transaction_read_only"
```

切換之後寫進新資料庫的內容**不會**回到舊資料庫。所以 C4 要在切換後立刻做；超過這個時間點，優先在新資料庫上修正。

| 風險 | 處理 |
| :--- | :--- |
| 來不及在到期前完成 | 停止服務後資料仍保留 90 天。可以升級成付費、搬完立刻刪除；試用機規格約 US$1/小時，不要放著 |
| 連線數用完 | 連線池改為 3；仍不夠就升到 `db-g1-small` |
| 記憶體不足 | 觀察一週的記憶體與延遲；同樣升到 `db-g1-small` |
| 誤把資料寫進舊資料庫 | 舊資料庫維持唯讀，寫入會直接失敗，不會悄悄分岔 |

---

## 5. 正規化後的資料模型（PLAN.md 4.2 P1）

### ER model

```mermaid
erDiagram
    tenants ||--o{ users : "擁有"
    tenants ||--o{ boards : "擁有"
    tenants ||--o{ ai_usage : "每日用量"
    boards ||--o{ board_columns : "包含"
    boards ||--o{ cards : "包含"
    board_columns ||--o{ cards : "放置"
    users |o--o{ cards : "負責"
    boards ||--o{ chat_sessions : "討論"
    users ||--o{ chat_sessions : "開啟"
    chat_sessions ||--o{ chat_messages : "包含"

    tenants {
        bigint id PK
        text name
        timestamptz created_at
    }
    users {
        bigint id PK
        bigint tenant_id FK
        text username UK
        text password_hash
        boolean is_guest
        varchar theme "可為空"
        varchar locale "可為空"
        timestamptz created_at
    }
    boards {
        bigint id PK
        bigint tenant_id FK
        varchar name "新增"
        jsonb previous_board_json "AI 復原快照，可為空"
        timestamptz updated_at
    }
    board_columns {
        bigint id PK
        bigint tenant_id FK
        bigint board_id FK
        varchar public_id "看板內唯一"
        varchar title
        varchar position "fractional index"
        integer wip_limit "可為空"
        timestamptz created_at
        timestamptz updated_at
    }
    cards {
        bigint id PK
        bigint tenant_id FK
        bigint board_id FK
        bigint column_id FK
        varchar public_id "看板內唯一"
        varchar title
        varchar details
        varchar position "fractional index"
        smallint priority "1 到 4，可為空"
        bigint assignee_id FK "可為空"
        date due_date "可為空"
        timestamptz created_at
        timestamptz updated_at
    }
    chat_sessions {
        bigint id PK
        bigint tenant_id FK
        bigint board_id FK
        bigint user_id FK
        varchar title "可為空"
        timestamptz created_at
        timestamptz updated_at
    }
    chat_messages {
        bigint id PK
        bigint tenant_id FK
        bigint session_id FK
        varchar role "user 或 assistant"
        text content
        integer prompt_tokens "可為空"
        integer candidates_tokens "可為空"
        timestamptz created_at
    }
    ai_usage {
        bigint id PK
        bigint tenant_id FK
        date usage_date "與 tenant_id 合為唯一"
        integer count
    }
```

這是 R4 完成後的樣子。樂觀鎖用的 `xmin` 是 PostgreSQL 的系統欄位，不必建立，所以沒有畫出來。

### 主要設計決定

- **`public_id` 與主鍵分開。** 現在的 ID（`col-backlog`、`card-1`）由範例看板或前端產生，每個租戶都一樣，不能當全域主鍵。內部用 `bigint`，API 繼續用 `public_id`，只要求同一張看板內唯一。
- **刻意保留的重複：`tenant_id` 和 `cards.board_id`。** 嚴格的第三正規化可以從上層推導出來。保留是為了讓 EF Core 的租戶過濾器直接套用，不必每次 join。複合外鍵保證它們不會不一致：卡片不能指到別張看板的欄位，也不能指派給別的租戶的使用者。
- **排序用 fractional index。** 移動一張卡片只更新一列。鍵由**後端**計算，前端只送前後鄰居的 ID。欄位必須用 `COLLATE "C"`，C# 端用 `StringComparison.Ordinal`，否則排序會不一致。
- **每次寫入先 `UPDATE boards SET updated_at = now()`。** 這會鎖住那一列，讓同一張看板的寫入依序執行：排序鍵不會撞，10 欄／200 張的上限也不會被同時的請求繞過。`boards.xmin` 也會跟著變，可以當整張看板的 ETag。
- **`previous_board_json` 維持 `jsonb`。** 它是整份存、整份還原的快照，不會查詢裡面的內容，拆開沒有好處。R3 開放 `priority` 等新欄位時，快照也要包含它們，否則 AI 復原會清掉這些值。
- **`board_columns` 而不是 `columns`**：避免和 `information_schema.columns` 混淆。
- 標籤、留言、子任務、成員與稽核屬於 PLAN.md 4.4，不在這次範圍。

---

## 6. 分四次發版（expand / contract）

Migration 在新版 App 啟動時執行，這時**舊版還在服務**，所以每一版的 schema 都必須能讓前一版繼續運作。

```mermaid
flowchart LR
    R1["R1 Expand<br/>建立新表<br/>JSON 與新表都寫，讀 JSON"] --> R2["R2 Backfill<br/>回填舊資料<br/>都寫，改讀新表"]
    R2 --> R3["R3 新 API<br/>細粒度 API、樂觀鎖<br/>只寫新表"]
    R3 --> R4["R4 Contract<br/>刪除 board_json<br/>移除舊 API"]
```

| 發版 | Migration | 讀 | 寫 | 可以回滾到 |
| :--- | :--- | :--- | :--- | :--- |
| R1 | M1 `AddBoardTables` | JSON | JSON + 新表 | 目前版本 |
| R2 | M2 `BackfillBoardTables` | 新表 | JSON + 新表 | R1 |
| R3 | M3 `MakeBoardJsonNullable` | 新表 | 新表 | R2（不能再回到 R1） |
| R4 | M4 `DropBoardJson` | 新表 | 新表 | R3（不能再回到 R2） |

**為什麼回填不能放在 R1：** M1 執行時，舊版還在寫 `board_json`，回填後的修改會漏掉。等 R1 全部上線、所有寫入都會同步到新表後，R2 才回填。

每一版上線後先觀察幾天。R2 和 R4 之前手動備份一次：

```powershell
gcloud sql backups create --instance=kanban-pg --project=kanban-prod-517109
```

### R1：Expand

- [ ] M1 建表，SQL 見第 7 節。
- [ ] 新增 `BoardColumn`、`Card`、`ChatSession`、`ChatMessage` 實體，都實作 `ITenantOwned` 並加上全域查詢過濾器。`Models/KanbanModels.cs` 已有同名的 `Card` DTO，實體放在 `Data/Entities`，用命名空間區分。
- [ ] `BoardRepository` 新增同步方法，用 `public_id` 比對後 upsert，**不要全刪重建**，否則 R3 開始使用的 `priority` 等欄位會被清掉。順序是：更新 `boards` → upsert 欄位 → upsert 卡片 → 刪除多餘卡片 → 刪除多餘欄位，全部在同一個交易。
- [ ] 所有寫入路徑都要同步：`UpdateAsync`、`UpdateFromAiAsync`、`UndoAiChangeAsync`、`ResetAsync`，以及 `TenantProvisioning.AddTenantWithOwner`。
- [ ] 測試：每條寫入路徑之後，從新表組回的看板都等於 `board_json`；租戶隔離涵蓋四張新表。
- [ ] 測試用的映像檔從 `postgres:17-alpine` 改成 `18`，和正式環境一致。

### R2：Backfill 並改讀新表

- [ ] 合併前先用附錄 B 檢查正式資料，全部為 0 才繼續。
- [ ] M2 回填，SQL 見第 7 節。它會從新表組回 JSON 逐一比對，不相等就中止。Migration 會回滾，新 revision 啟動失敗，流量留在 R1。
- [ ] `GetAsync` 改讀新表；`GET /api/kanban` 的 JSON 格式不變，前端不必修改。
- [ ] 繼續寫 `board_json`，保留回滾到 R1 的能力。

### R3：細粒度 API 與樂觀鎖

| 方法與路徑 | 用途 | `If-Match` |
| :--- | :--- | :--- |
| `GET /api/boards/{boardId}` | 整張看板，每個欄位與卡片都帶 `version` | — |
| `POST /api/boards/{boardId}/cards` | 新增卡片 | — |
| `PATCH .../cards/{cardId}` | 修改標題、內容、優先度、負責人、到期日 | 卡片 |
| `POST .../cards/{cardId}/move` | `{ columnId, beforeId, afterId }` | 卡片 |
| `DELETE .../cards/{cardId}` | 刪除卡片 | 卡片 |
| `POST .../columns`、`PATCH .../columns/{columnId}` | 新增、修改欄位 | 修改時：欄位 |

- [ ] 樂觀鎖：實體加上 `[Timestamp] public uint Version { get; set; }`，[Npgsql 會對應到 `xmin`](https://www.npgsql.org/efcore/modeling/concurrency.html)。`DbUpdateConcurrencyException` 轉成 `409`，並附上最新內容。缺少 `If-Match` 回 `428`。
- [ ] PLAN.md 指定過期時回 `409`。HTTP 標準對 `If-Match` 不符的回應是 `412`；這裡沿用 PLAN，因為前端只需要處理一種衝突。
- [ ] 前端改用細粒度 API。收到 `409` 時重新載入那張卡片，並保留使用者正在輸入的內容。
- [ ] `PUT /api/kanban` 保留到 R4，讓還沒重新整理的分頁可以繼續用。
- [ ] M3 把 `board_json` 改成可為空，並從 EF 模型移除這個屬性。EF 會自動產生 `DropColumn`，**要手動改成 `AlterColumn`**；R2 還在讀寫這個欄位，現在刪掉會讓它出錯。
- [ ] AI 對話、復原與重置繼續走 R1 的同步方法。Function calling（PLAN.md 4.3）之後直接使用這組服務。
- [ ] 保存對話到 `chat_sessions`、`chat_messages` 可以獨立進行。現在的對話只存在瀏覽器，沒有資料要回填。上線前先決定保留多久。

### R4：Contract

- [ ] 確認 R3 已穩定，手動備份。
- [ ] M4 刪除 `board_json`，並把 `boards.tenant_id` 的唯一索引改成一般索引。
- [ ] 移除 `PUT /api/kanban`。
- [ ] 「一個租戶多張看板」要等 R4 **完全上線後的下一版**才開放建立，因為 R3 仍假設只有一張（`SingleOrDefaultAsync`）。同時更新 [GLOSSARY.md](../GLOSSARY.md) 對 Tenant 與 Board 的定義。

---

## 7. Migration SQL

以下 SQL 用 `migrationBuilder.Sql(...)` 放進 EF Core migration。`DEFERRABLE` 和 `ON DELETE SET NULL (欄位)` 是 EF Core 的設定無法表達的部分；其餘可以用 Fluent API 產生，再和這裡比對。

### M1 `AddBoardTables`（R1）

```sql
-- 複合外鍵的目標：讓子表可以證明「同一個租戶」
ALTER TABLE users  ADD CONSTRAINT "AK_users_id_tenant_id"  UNIQUE (id, tenant_id);
ALTER TABLE boards ADD CONSTRAINT "AK_boards_id_tenant_id" UNIQUE (id, tenant_id);
ALTER TABLE boards ADD COLUMN name varchar(100) NOT NULL DEFAULT 'Kanban Studio';

CREATE TABLE board_columns (
    id         bigint GENERATED BY DEFAULT AS IDENTITY CONSTRAINT "PK_board_columns" PRIMARY KEY,
    tenant_id  bigint       NOT NULL,
    board_id   bigint       NOT NULL,
    public_id  varchar(64)  NOT NULL,
    title      varchar(100) NOT NULL,
    position   varchar(64)  COLLATE "C" NOT NULL,
    wip_limit  integer      NULL CONSTRAINT "CK_board_columns_wip_limit" CHECK (wip_limit > 0),
    created_at timestamptz  NOT NULL,
    updated_at timestamptz  NOT NULL,
    CONSTRAINT "FK_board_columns_boards" FOREIGN KEY (board_id, tenant_id)
        REFERENCES boards (id, tenant_id) ON DELETE CASCADE,
    CONSTRAINT "AK_board_columns_id_board_id" UNIQUE (id, board_id),
    CONSTRAINT "UQ_board_columns_board_id_public_id" UNIQUE (board_id, public_id),
    CONSTRAINT "UQ_board_columns_board_id_position" UNIQUE (board_id, position)
        DEFERRABLE INITIALLY DEFERRED
);

CREATE TABLE cards (
    id          bigint GENERATED BY DEFAULT AS IDENTITY CONSTRAINT "PK_cards" PRIMARY KEY,
    tenant_id   bigint        NOT NULL,
    board_id    bigint        NOT NULL,
    column_id   bigint        NOT NULL,
    public_id   varchar(64)   NOT NULL,
    title       varchar(200)  NOT NULL,
    details     varchar(2000) NOT NULL DEFAULT '',
    position    varchar(64)   COLLATE "C" NOT NULL,
    priority    smallint      NULL CONSTRAINT "CK_cards_priority" CHECK (priority BETWEEN 1 AND 4),
    assignee_id bigint        NULL,
    due_date    date          NULL,
    created_at  timestamptz   NOT NULL,
    updated_at  timestamptz   NOT NULL,
    CONSTRAINT "FK_cards_boards" FOREIGN KEY (board_id, tenant_id)
        REFERENCES boards (id, tenant_id) ON DELETE CASCADE,
    -- 欄位一定屬於同一張看板；還有卡片的欄位不能刪
    CONSTRAINT "FK_cards_board_columns" FOREIGN KEY (column_id, board_id)
        REFERENCES board_columns (id, board_id) ON DELETE NO ACTION,
    -- 負責人一定屬於同一個租戶；刪除使用者時只清空 assignee_id
    CONSTRAINT "FK_cards_users_assignee" FOREIGN KEY (assignee_id, tenant_id)
        REFERENCES users (id, tenant_id) ON DELETE SET NULL (assignee_id),
    CONSTRAINT "UQ_cards_board_id_public_id" UNIQUE (board_id, public_id),
    CONSTRAINT "UQ_cards_column_id_position" UNIQUE (column_id, position)
        DEFERRABLE INITIALLY DEFERRED
);
CREATE INDEX "IX_cards_assignee_id" ON cards (assignee_id) WHERE assignee_id IS NOT NULL;

CREATE TABLE chat_sessions (
    id         bigint GENERATED BY DEFAULT AS IDENTITY CONSTRAINT "PK_chat_sessions" PRIMARY KEY,
    tenant_id  bigint       NOT NULL,
    board_id   bigint       NOT NULL,
    user_id    bigint       NOT NULL,
    title      varchar(200) NULL,
    created_at timestamptz  NOT NULL,
    updated_at timestamptz  NOT NULL,
    CONSTRAINT "AK_chat_sessions_id_tenant_id" UNIQUE (id, tenant_id),
    CONSTRAINT "FK_chat_sessions_boards" FOREIGN KEY (board_id, tenant_id)
        REFERENCES boards (id, tenant_id) ON DELETE CASCADE,
    CONSTRAINT "FK_chat_sessions_users" FOREIGN KEY (user_id, tenant_id)
        REFERENCES users (id, tenant_id) ON DELETE CASCADE
);
CREATE INDEX "IX_chat_sessions_board_id" ON chat_sessions (board_id);
CREATE INDEX "IX_chat_sessions_user_id_updated_at" ON chat_sessions (user_id, updated_at DESC);

CREATE TABLE chat_messages (
    id                bigint GENERATED BY DEFAULT AS IDENTITY CONSTRAINT "PK_chat_messages" PRIMARY KEY,
    tenant_id         bigint      NOT NULL,
    session_id        bigint      NOT NULL,
    role              varchar(16) NOT NULL CONSTRAINT "CK_chat_messages_role" CHECK (role IN ('user', 'assistant')),
    content           text        NOT NULL,
    prompt_tokens     integer     NULL,
    candidates_tokens integer     NULL,
    created_at        timestamptz NOT NULL,
    CONSTRAINT "FK_chat_messages_chat_sessions" FOREIGN KEY (session_id, tenant_id)
        REFERENCES chat_sessions (id, tenant_id) ON DELETE CASCADE
);
CREATE INDEX "IX_chat_messages_session_id_id" ON chat_messages (session_id, id);
```

`position` 的唯一條件設成 `DEFERRABLE`，在交易結束時才檢查，所以同一個交易裡可以交換兩張卡片的位置。

### M2 `BackfillBoardTables`（R2）

```sql
-- 擋住看板寫入（讀取不受影響），直到交易結束。R1 也是先寫 boards，所以不會死結。
LOCK TABLE boards IN SHARE ROW EXCLUSIVE MODE;

-- 第 n 個（從 0 起算）排序鍵：a0…az，接著 b00…bzz，與 fractional-indexing 格式相同
CREATE FUNCTION pg_temp.order_key(n int) RETURNS text LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE WHEN n < 62 THEN 'a' || substr(d, n + 1, 1)
                ELSE 'b' || substr(d, (n - 62) / 62 + 1, 1) || substr(d, (n - 62) % 62 + 1, 1) END
    FROM (VALUES ('0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz')) v(d)
$$;

-- 以 board_json 為準重建。這時還沒有任何功能會寫 priority、assignee_id、due_date、wip_limit。
DELETE FROM cards;
DELETE FROM board_columns;

INSERT INTO board_columns (tenant_id, board_id, public_id, title, position, created_at, updated_at)
SELECT b.tenant_id, b.id, c.value->>'id', c.value->>'title',
       pg_temp.order_key(c.ordinality::int - 1), b.updated_at, b.updated_at
FROM boards b, jsonb_array_elements(b.board_json->'columns') WITH ORDINALITY c;

INSERT INTO cards (tenant_id, board_id, column_id, public_id, title, details, position, created_at, updated_at)
SELECT b.tenant_id, b.id, bc.id, x.value, k.card->>'title', k.card->>'details',
       pg_temp.order_key(x.ordinality::int - 1), b.updated_at, b.updated_at
FROM boards b
CROSS JOIN LATERAL jsonb_array_elements(b.board_json->'columns') c
JOIN board_columns bc ON bc.board_id = b.id AND bc.public_id = c.value->>'id'
CROSS JOIN LATERAL jsonb_array_elements_text(c.value->'cardIds') WITH ORDINALITY x
CROSS JOIN LATERAL (SELECT b.board_json->'cards'->x.value AS card) k;

-- 從新資料表組回 JSON，任何一張看板不相等就中止，整個 migration 會回滾
DO $$
DECLARE bad bigint;
BEGIN
    SELECT count(*) INTO bad
    FROM boards b
    WHERE b.board_json IS DISTINCT FROM jsonb_build_object(
        'columns', (SELECT coalesce(jsonb_agg(jsonb_build_object(
                'id', bc.public_id, 'title', bc.title,
                'cardIds', (SELECT coalesce(jsonb_agg(ca.public_id ORDER BY ca.position), '[]')
                            FROM cards ca WHERE ca.column_id = bc.id)) ORDER BY bc.position), '[]')
            FROM board_columns bc WHERE bc.board_id = b.id),
        'cards', (SELECT coalesce(jsonb_object_agg(ca.public_id, jsonb_build_object(
                'id', ca.public_id, 'title', ca.title, 'details', ca.details)), '{}')
            FROM cards ca WHERE ca.board_id = b.id));
    IF bad > 0 THEN
        RAISE EXCEPTION 'backfill mismatch on % board(s)', bad;
    END IF;
END $$;
```

### M3 `MakeBoardJsonNullable`（R3）

```sql
ALTER TABLE boards ALTER COLUMN board_json DROP NOT NULL;
```

### M4 `DropBoardJson`（R4）

```sql
DROP INDEX "IX_boards_tenant_id";
CREATE INDEX "IX_boards_tenant_id" ON boards (tenant_id);
ALTER TABLE boards DROP COLUMN board_json;
```

---

## 8. 驗證狀態與驗收

**已在本機用測試資料試過：**

- PostgreSQL 18.7：M1～M4 都能套用；200 張卡片的排序正確；M2 可以重跑，資料不一致時會中止並回滾。
- PostgreSQL 18.7：跨看板的欄位、跨租戶的負責人、刪除非空欄位都會被拒絕；刪除租戶會清掉所有子資料。
- PostgreSQL 16：附錄 A、唯讀切換、`pg_dump` / `pg_restore`，以及還原後的擁有者與序列。

- Terraform 片段通過 `terraform validate`（provider 7.46.2），沒有跑過 `plan`。

**還沒有驗證：** 正式資料、Cloud SQL 上的執行、PowerShell 指令的實際執行（只檢查過參數傳遞），以及 EF Core 產生的 migration。階段 B 的預演就是為了補上前三項。

**完成的條件：**

- [ ] 搬遷：C4 全部通過，新執行個體有成功的自動備份，並完成一次還原演練。
- [ ] 正規化：兩個分頁同時修改不同卡片，兩邊的修改都保留；修改同一張卡片時，後送出的收到 `409`。
- [ ] 正規化：拖曳一張卡片只更新一列 `cards` 和一列 `boards`。

---

## 附錄 A：`verify.sql`

核對搬遷前後的筆數、最大 ID 與內容雜湊：

```sql
SET TIME ZONE 'UTC';
SELECT 'tenants' AS t, count(*), max(id), md5(string_agg(x::text, '|' ORDER BY id)) FROM tenants x
UNION ALL SELECT 'users', count(*), max(id), md5(string_agg(x::text, '|' ORDER BY id)) FROM users x
UNION ALL SELECT 'boards', count(*), max(id), md5(string_agg(x::text, '|' ORDER BY id)) FROM boards x
UNION ALL SELECT 'ai_usage', count(*), max(id), md5(string_agg(x::text, '|' ORDER BY id)) FROM ai_usage x
UNION ALL SELECT 'migrations', count(*), NULL, md5(string_agg("MigrationId", '|' ORDER BY "MigrationId")) FROM "__EFMigrationsHistory";
```

## 附錄 B：`preflight.sql`

檢查 `board_json` 能不能正規化。早期的看板可能是在輸入驗證加上之前寫入的。任何一項不是 0，先修正那張看板：

```sql
WITH col AS (
    SELECT b.id AS board_id, c.value AS c
    FROM boards b, jsonb_array_elements(b.board_json->'columns') c
), placed AS (
    SELECT col.board_id, x.value AS card_id
    FROM col, jsonb_array_elements_text(
        CASE jsonb_typeof(c->'cardIds') WHEN 'array' THEN c->'cardIds' ELSE '[]' END) x
), card AS (
    SELECT b.id AS board_id, k.key, k.value AS c
    FROM boards b, jsonb_each(b.board_json->'cards') k
)
SELECT 'cardIds 不是陣列' AS problem, count(*) FROM col WHERE jsonb_typeof(c->'cardIds') IS DISTINCT FROM 'array'
UNION ALL SELECT '欄位 id 或標題缺漏、過長', count(*) FROM col
    WHERE coalesce(length(c->>'id'), 0) NOT BETWEEN 1 AND 64 OR coalesce(length(c->>'title'), 0) NOT BETWEEN 1 AND 100
UNION ALL SELECT '同一看板的欄位 id 重複', count(*) FROM (SELECT 1 FROM col GROUP BY board_id, c->>'id' HAVING count(*) > 1) d
UNION ALL SELECT '卡片放在兩個位置', count(*) FROM (SELECT 1 FROM placed GROUP BY board_id, card_id HAVING count(*) > 1) d
UNION ALL SELECT '欄位列出不存在的卡片', count(*) FROM placed p
    WHERE NOT EXISTS (SELECT 1 FROM card WHERE card.board_id = p.board_id AND card.key = p.card_id)
UNION ALL SELECT '卡片不在任何欄位', count(*) FROM card
    WHERE NOT EXISTS (SELECT 1 FROM placed p WHERE p.board_id = card.board_id AND p.card_id = card.key)
UNION ALL SELECT '卡片欄位缺漏、過長或 id 不符', count(*) FROM card
    WHERE c->>'id' IS DISTINCT FROM key OR length(key) NOT BETWEEN 1 AND 64
       OR coalesce(length(c->>'title'), 0) NOT BETWEEN 1 AND 200
       OR c->>'details' IS NULL OR length(c->>'details') > 2000;
```
