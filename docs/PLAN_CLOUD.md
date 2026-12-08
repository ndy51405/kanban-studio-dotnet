# GCP 雲端部署計畫：Cloud Run + Cloud SQL（`PLAN_CLOUD.md`）

## 摘要

本文件規劃如何把 **Kanban Studio**（ASP.NET Core 10 + React/Vite + Gemini）部署到 Google Cloud 的 **Cloud Run**，並把資料庫從 SQLite 搬到 **Cloud SQL for PostgreSQL**。

目前專案已經是「單一容器」架構：[Dockerfile](../Dockerfile) 用多階段建置把前端打包進 .NET 映像檔，容器監聽 `8000` port。這部分可以直接沿用。**唯一必須改的是資料層**：Cloud Run 容器內的檔案是暫時的，而且會同時開多個實例，所以 SQLite 檔案 `pm.db` 不能留在容器裡。

**工作分成五塊：**

| # | 工作 | 說明 |
| :--- | :--- | :--- |
| 1 | 程式修改 | `DatabaseService` 從 SQLite 改成 PostgreSQL（Npgsql），並調整測試與本機開發環境 |
| 2 | GCP 基礎建設 | Artifact Registry、Cloud SQL、Secret Manager、服務帳號 |
| 3 | 部署到 Cloud Run | 建置映像檔、部署服務、用 IAP 限制存取 |
| 4 | 資料搬移與維運 | 把現有 `pm.db` 的資料匯入 PostgreSQL；備份、監控、成本控管 |
| 5 | 多環境與 CI/CD | Schema 遷移工具、staging 環境、GitHub Actions 自動部署，分階段導入（第 8 節） |

---

## 1. 目標架構

```mermaid
flowchart LR
    User["使用者瀏覽器"] -->|"HTTPS（Google 帳號登入）"| IAP["Identity-Aware Proxy"]
    IAP --> CR["Cloud Run 服務 kanban-studio<br/>.NET API + React 靜態檔<br/>0～3 個實例"]
    CR -->|"Unix socket /cloudsql/..."| SQL[("Cloud SQL<br/>PostgreSQL")]
    CR -->|HTTPS| Gemini["Gemini API"]
    SM["Secret Manager<br/>DB 連線字串 / Gemini 金鑰 / 初始密碼"] -.注入環境變數.-> CR
    AR["Artifact Registry<br/>容器映像檔"] -.部署.-> CR
    CB["Cloud Build"] -->|建置並推送| AR
```

**Cloud Run 負責的事**：HTTPS 憑證、依流量自動增減實例（沒有流量時縮到 0）、日誌收集。不需要自己管主機或反向代理。

---

## 2. 上線前的安全前提

後端 API 目前**沒有驗證機制**（前端只在 `localStorage` 存使用者名稱），預設帳號 `user` / `password` 也寫死在 [DatabaseService.cs](../backend/src/KanbanStudio.Api/Data/DatabaseService.cs) 裡。直接公開的話，任何人都能讀寫看板，也能呼叫 `/api/chat` 消耗 Gemini 額度。

本計畫的做法：

- **用 IAP（Identity-Aware Proxy）保護整個 Cloud Run 服務**：只有你指定的 Google 帳號能連進來。Cloud Run 可以直接啟用 IAP，不需要另外架負載平衡器。
- **初始密碼改由 Secret Manager 提供**，不再寫死 `password`（見 3.1 節）。
- **Gemini API Key 設定用量上限**，並設定 GCP 帳單預算警示。
- 長期仍應實作真正的 API 驗證（見 [PLAN_ENTERPRISE.md](PLAN_ENTERPRISE.md) 的 P0 項目）。做完以後，才考慮拿掉 IAP、對外公開。

---

## 3. 程式修改

### 3.1 `DatabaseService` 改用 PostgreSQL

**原則：維持現有的資料表結構和公開方法，只換資料庫驅動。** 控制器和前端都不用改。資料表正規化（拆出欄位、卡片等資料表）留給 [PLAN_ENTERPRISE.md](PLAN_ENTERPRISE.md)。

| 項目 | 現在（SQLite） | 改成（PostgreSQL） |
| :--- | :--- | :--- |
| NuGet 套件 | `Microsoft.Data.Sqlite` | `Npgsql` |
| 連線設定 | `DATABASE_PATH`（檔案路徑） | `ConnectionStrings__Default`（連線字串，由環境變數提供） |
| 主鍵 | `INTEGER PRIMARY KEY AUTOINCREMENT` | `BIGINT GENERATED ALWAYS AS IDENTITY` |
| 時間欄位 | `TEXT`（ISO 字串） | `TIMESTAMPTZ` |
| 看板 JSON | `TEXT` | `JSONB` |
| 取得新 id | `SELECT last_insert_rowid()` | `INSERT ... RETURNING id` |
| 連線初始化 | `PRAGMA foreign_keys / journal_mode` | 移除（PostgreSQL 預設就會檢查外鍵） |
| 連線管理 | 每次開檔案 | 註冊 `NpgsqlDataSource` 單例，使用內建連線池 |

PostgreSQL 版的資料表：

```sql
CREATE TABLE IF NOT EXISTS users (
    id            BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    username      TEXT UNIQUE NOT NULL,
    password_hash TEXT NOT NULL,
    created_at    TIMESTAMPTZ NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS boards (
    id         BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id    BIGINT NOT NULL UNIQUE REFERENCES users(id) ON DELETE CASCADE,
    board_json JSONB NOT NULL,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
);
```

（`username` 和 `user_id` 已經有 `UNIQUE`，會自動建索引，原本另外建的兩個索引可以拿掉。）

**`InitDb()` 要能承受多個實例同時啟動。** Cloud Run 可能同時啟動好幾個實例，每個都會在 [Program.cs](../backend/src/KanbanStudio.Api/Program.cs) 呼叫 `InitDb()`。PostgreSQL 的 `CREATE TABLE IF NOT EXISTS` 在並行執行時仍可能出錯，所以：

1. 在交易一開始取得 advisory lock：`SELECT pg_advisory_xact_lock(<固定數字>);`，讓同一時間只有一個實例在初始化。
2. 建立預設帳號改用 `INSERT ... ON CONFLICT (username) DO NOTHING`。
3. 預設帳號的初始密碼改讀環境變數 `INITIAL_ADMIN_PASSWORD`。**正式環境沒設定時直接拒絕啟動**；開發環境可以退回 `password`。

> `CREATE TABLE IF NOT EXISTS` 只適合第一版。之後要改 schema 時，改用 DbUp 版本化腳本，並由獨立的 Cloud Run Job 執行，見 8.3 節。

### 3.2 其他程式與設定

- [Program.cs](../backend/src/KanbanStudio.Api/Program.cs)：註冊 `NpgsqlDataSource`（從 `ConnectionStrings:Default` 讀取），`DatabaseService` 改成透過它取得連線。
- **連線池上限**：連線字串加上 `Maximum Pool Size=5`。最小規格的 Cloud SQL 只允許約 25 條連線，3 個實例 × 5 條才不會超過。
- **CORS**：前後端同源，正式環境不需要 `AllowAnyOrigin`。改成只在開發環境啟用。
- [Dockerfile](../Dockerfile)：移除 `ENV DATABASE_PATH`、`VOLUME ["/app/data"]` 和 `mkdir /app/data`。
- [.env.example](../.env.example)：拿掉 `DATABASE_PATH`，加上 `ConnectionStrings__Default` 和 `INITIAL_ADMIN_PASSWORD` 的範例。
- **Port**：映像檔固定監聽 `8000`，部署時用 `--port=8000` 告訴 Cloud Run 即可，不必改程式。

### 3.3 本機開發環境

[docker-compose.yml](../docker-compose.yml) 加一個 PostgreSQL 服務，取代原本掛載 `./data`：

```yaml
services:
  db:
    image: postgres:17
    environment:
      POSTGRES_DB: kanban
      POSTGRES_USER: kanban
      POSTGRES_PASSWORD: kanban_dev
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U kanban"]
      interval: 5s
      retries: 10

  kanban-studio:
    build: .
    ports:
      - "8000:8000"
    env_file:
      - path: .env
        required: false
    environment:
      - ASPNETCORE_ENVIRONMENT=Development
      - ConnectionStrings__Default=Host=db;Database=kanban;Username=kanban;Password=kanban_dev
    depends_on:
      db:
        condition: service_healthy

volumes:
  pgdata:
```

不用 Docker 跑後端（`dotnet run`）時，在 `appsettings.Development.json` 設定 `Host=localhost` 的連線字串，只用 `docker compose up db` 啟動資料庫。[scripts/](../scripts/) 底下的 start/stop 腳本也要跟著調整。

### 3.4 測試

[CustomWebApplicationFactory.cs](../backend/tests/KanbanStudio.Tests/CustomWebApplicationFactory.cs) 目前會為每個測試建立一個暫存的 SQLite 檔案，需要改成：

- 使用 **Testcontainers for .NET**（`Testcontainers.PostgreSql` 套件）在測試時自動啟動一個 PostgreSQL 容器。執行測試的機器需要有 Docker。
- 每個測試工廠各自建立一個資料庫，或在測試之間清空資料表，避免測試互相影響。
- 移除 `File.Delete(_dbPath)` 這類清理檔案的程式。
- 新增一個測試：多個 `InitDb()` 並行執行時不會出錯，也只會建立一個預設帳號。

---

## 4. GCP 基礎建設

以下指令用 bash 語法，可以在 **Cloud Shell** 執行，或在本機安裝 gcloud CLI 後用 Git Bash 執行。把 `your-project-id` 換成你的 GCP 專案 ID。

> **區域**：使用者在台灣的話，`asia-east1`（彰化）延遲最低，Cloud Run 和 Cloud SQL 都有支援。Cloud Run 和 Cloud SQL 務必放在**同一個區域**。

### 4.1 變數與啟用 API

```bash
export PROJECT_ID=your-project-id
export REGION=asia-east1
export REPO=kanban
export IMAGE=${REGION}-docker.pkg.dev/${PROJECT_ID}/${REPO}/kanban-studio
export SQL_INSTANCE=kanban-db
export SA=kanban-run@${PROJECT_ID}.iam.gserviceaccount.com

gcloud config set project $PROJECT_ID

gcloud services enable \
  run.googleapis.com \
  sqladmin.googleapis.com \
  artifactregistry.googleapis.com \
  cloudbuild.googleapis.com \
  secretmanager.googleapis.com \
  iap.googleapis.com
```

### 4.2 Artifact Registry

```bash
gcloud artifacts repositories create $REPO \
  --repository-format=docker --location=$REGION
```

### 4.3 Cloud SQL for PostgreSQL

```bash
# 最小規格：shared-core 的 db-f1-micro 只有 Enterprise 版才有，必須明確指定 --edition
gcloud sql instances create $SQL_INSTANCE \
  --database-version=POSTGRES_17 \
  --edition=ENTERPRISE \
  --tier=db-f1-micro \
  --region=$REGION \
  --storage-type=SSD --storage-size=10GB --storage-auto-increase \
  --backup-start-time=18:00 \
  --enable-point-in-time-recovery \
  --deletion-protection

gcloud sql databases create kanban --instance=$SQL_INSTANCE

# 產生隨機密碼，建立應用程式專用帳號（不要讓程式用 postgres 管理員帳號）
DB_PASSWORD=$(openssl rand -base64 24)
gcloud sql users create kanban --instance=$SQL_INSTANCE --password="$DB_PASSWORD"
```

> `db-f1-micro` 是共享核心，不在 Cloud SQL 的 SLA 範圍內，適合個人或小團隊。需要更穩定時，改成 `db-custom-1-3840` 等專用核心規格。

> `--backup-start-time` 是 UTC 時間，`18:00` 等於台灣時間凌晨 2 點。

### 4.4 Secret Manager

把三個機密存成 secret。Cloud Run 會透過 Unix socket 連到 Cloud SQL，路徑是 `/cloudsql/<連線名稱>`：

```bash
CONN_NAME=$(gcloud sql instances describe $SQL_INSTANCE --format='value(connectionName)')

# 1. 資料庫連線字串（包含密碼，所以整串都當作機密）
printf '%s' "Host=/cloudsql/${CONN_NAME};Database=kanban;Username=kanban;Password=${DB_PASSWORD};Maximum Pool Size=5" \
  | gcloud secrets create kanban-db-conn --data-file=-

# 2. Gemini API Key（read -s 不會把輸入顯示在畫面上，也不會留在 shell 歷史紀錄）
read -s -p "Gemini API Key: " GEMINI_KEY; echo
printf '%s' "$GEMINI_KEY" | gcloud secrets create gemini-api-key --data-file=-

# 3. 預設帳號 user 的初始密碼
openssl rand -base64 18 | tr -d '\n' | gcloud secrets create kanban-initial-password --data-file=-

unset DB_PASSWORD GEMINI_KEY
```

之後要查看初始密碼時，執行：

```bash
gcloud secrets versions access latest --secret=kanban-initial-password
```

### 4.5 Cloud Run 專用服務帳號

只給服務需要的最小權限：

```bash
gcloud iam service-accounts create kanban-run --display-name="Kanban Cloud Run"

gcloud projects add-iam-policy-binding $PROJECT_ID \
  --member=serviceAccount:$SA --role=roles/cloudsql.client

for s in kanban-db-conn gemini-api-key kanban-initial-password; do
  gcloud secrets add-iam-policy-binding $s \
    --member=serviceAccount:$SA --role=roles/secretmanager.secretAccessor
done
```

---

## 5. 部署到 Cloud Run

### 5.1 建置映像檔

在專案根目錄執行，沿用現有的 Dockerfile。用 git commit SHA 當標籤，方便回滾：

```bash
TAG=$(git rev-parse --short HEAD)
gcloud builds submit --tag ${IMAGE}:${TAG} .
```

### 5.2 部署服務

```bash
gcloud run deploy kanban-studio \
  --image=${IMAGE}:${TAG} \
  --region=$REGION \
  --service-account=$SA \
  --port=8000 \
  --add-cloudsql-instances=$CONN_NAME \
  --set-secrets=ConnectionStrings__Default=kanban-db-conn:latest,GEMINI_API_KEY=gemini-api-key:latest,INITIAL_ADMIN_PASSWORD=kanban-initial-password:latest \
  --set-env-vars=ASPNETCORE_ENVIRONMENT=Production \
  --cpu=1 --memory=512Mi \
  --min-instances=0 --max-instances=3 \
  --cpu-boost \
  --no-allow-unauthenticated
```

參數說明：

| 參數 | 用途 |
| :--- | :--- |
| `--add-cloudsql-instances` | 讓 Cloud Run 在容器內建立 `/cloudsql/...` 的 Unix socket 連到 Cloud SQL |
| `--set-secrets` | 把 Secret Manager 的值注入成環境變數。`ConnectionStrings__Default` 會被 ASP.NET Core 讀成 `ConnectionStrings:Default` |
| `--min-instances=0` | 沒有流量時縮到 0，最省錢；代價是閒置後第一個請求會有幾秒的冷啟動。在意的話改成 `1`（會持續計費） |
| `--max-instances=3` | 搭配連線池上限 5，總連線數不會超過 Cloud SQL 的限制 |
| `--cpu-boost` | 啟動時暫時給更多 CPU，縮短 .NET 的冷啟動時間 |
| `--no-allow-unauthenticated` | 不允許匿名存取，搭配下一步的 IAP |

### 5.3 啟用 IAP，只允許指定的 Google 帳號

```bash
# 啟用 IAP（依 gcloud 版本，可能要改用 gcloud beta run services update）
gcloud run services update kanban-studio --region=$REGION --iap

# 允許 IAP 呼叫這個 Cloud Run 服務
PROJECT_NUMBER=$(gcloud projects describe $PROJECT_ID --format='value(projectNumber)')
gcloud run services add-iam-policy-binding kanban-studio --region=$REGION \
  --member=serviceAccount:service-${PROJECT_NUMBER}@gcp-sa-iap.iam.gserviceaccount.com \
  --role=roles/run.invoker

# 允許你的 Google 帳號通過 IAP（要開放給其他人時，重複這一步）
gcloud iap web add-iam-policy-binding \
  --resource-type=cloud-run --service=kanban-studio --region=$REGION \
  --member=user:<你的 Google 帳號> \
  --role=roles/iap.httpsResourceAccessor
```

第一次啟用 IAP 時，GCP 可能會要求先設定 OAuth 同意畫面。依主控台的指示完成即可。

### 5.4 驗證

1. 執行 `gcloud run services describe kanban-studio --region=$REGION --format='value(status.url)'` 取得網址，用瀏覽器開啟，應該會先要求 Google 登入。
2. 開啟 `<網址>/api/health`，應回傳正常。
3. 用 `user` 和 Secret Manager 裡的初始密碼登入，確認看板可以讀寫，重新整理後資料還在。
4. 測試 AI 聊天功能，確認 Gemini 金鑰有生效。
5. 查看 Cloud Logging 有沒有錯誤：`gcloud run services logs read kanban-studio --region=$REGION --limit=50`。

### 5.5 後續更新與回滾

```bash
# 更新：建置新版並部署（其他設定會沿用上一版）
TAG=$(git rev-parse --short HEAD)
gcloud builds submit --tag ${IMAGE}:${TAG} .
gcloud run deploy kanban-studio --image=${IMAGE}:${TAG} --region=$REGION

# 回滾：把流量切回上一個 revision
gcloud run revisions list --service=kanban-studio --region=$REGION
gcloud run services update-traffic kanban-studio --region=$REGION --to-revisions=<revision 名稱>=100
```

建議把更新流程寫成 `scripts/deploy-gcp.sh` 和 `scripts/deploy-gcp.ps1`，跟現有的 start/stop 腳本放在一起。之後再改成 GitHub Actions 自動部署，並加上遷移 Job 和 canary 發布，見第 8 節。

### 5.6 自訂網域（選用）

預設網址是 `https://kanban-studio-xxxxx.asia-east1.run.app`，可以直接使用。要換成自己的網域，可以用 Cloud Run 的網域對應（domain mapping，部分區域仍是預覽功能），或改架全域外部 HTTPS 負載平衡器（每月約多 US$18 以上）。如果只是自己或小團隊用，建議先用預設網址。

---

## 6. 資料搬移（SQLite → PostgreSQL）

目前 `data/pm.db` 只有 `users` 和 `boards` 兩張表，資料量很小。搬移步驟：

1. **在本機用 Cloud SQL Auth Proxy 連到 Cloud SQL**（需要先安裝 proxy，並用 `gcloud auth application-default login` 登入）：
   ```bash
   cloud-sql-proxy --port 5433 $CONN_NAME
   ```
2. **先部署一次新版服務**，讓 `InitDb()` 建好資料表和預設帳號。
3. **寫一支一次性的搬移程式**（例如 `tools/MigrateSqliteToPostgres`，用 C# 寫，同時引用 `Microsoft.Data.Sqlite` 和 `Npgsql`）：
   - 讀出 SQLite 的每個使用者和看板。
   - 用 `INSERT ... ON CONFLICT (username) DO UPDATE` 寫入 users，**保留原本的 `password_hash`**（雜湊格式不變，舊密碼仍然有效）。
   - 用 `INSERT ... ON CONFLICT (user_id) DO UPDATE` 寫入 boards，`board_json` 轉成 `jsonb`。
   - 連到 `Host=localhost;Port=5433;...`（經由 proxy）。
4. **驗證**：登入網站，確認看板內容跟本機一致。
5. 原本的 `pm.db` 保留一段時間當作備份，確認沒問題再刪除。

> 搬移會覆寫 `user` 的密碼雜湊，也就是說會改回原本 SQLite 裡的密碼。如果原本還是預設的 `password`，搬完後要立刻改密碼（目前沒有改密碼的 API，可以用 proxy 直接更新資料庫，或略過 users 只搬 boards）。

---

## 7. 維運

### 7.1 備份

- Cloud SQL **自動每日備份**和**時間點還原（PITR）**已在 4.3 節開啟，預設保留 7 天。
- 建立執行個體時已加上 `--deletion-protection`，可以防止誤刪。
- **實際演練一次還原**：把備份還原到一個新的測試執行個體，確認資料完整，再刪掉測試執行個體。

### 7.2 監控

- Cloud Run 的日誌會自動送到 Cloud Logging，不需要另外設定。
- 建立告警：Cloud Run 5xx 錯誤率、Cloud SQL CPU 使用率和連線數、Cloud SQL 儲存空間。
- 服務受 IAP 保護，外部的 Uptime Check 打不進來，所以改用上面的指標告警。

### 7.3 成本控管

- 設定 GCP **帳單預算警示**（例如每月 US$30，在 50%、90%、100% 時通知）。
- 在 Google AI Studio 或 GCP 為 Gemini API 設定用量上限。

---

## 8. 多環境、Schema 遷移與 CI/CD

前面幾節只規劃了一個正式環境，部署也靠手動執行指令。本節說明怎麼擴充成多環境，並把部署自動化。**原則是：同一個映像檔、不同的設定，加上嚴格隔離的資料。**

### 8.1 環境分層

| 環境 | 用途 | 資料庫 | 生命週期 |
| :--- | :--- | :--- | :--- |
| **Local** | 開發者在本機寫程式 | `docker compose` 啟動的 PostgreSQL，放種子資料（3.3） | 隨時可以砍掉重建 |
| **CI** | 每個 PR 自動跑測試 | Testcontainers 臨時啟動 PostgreSQL（3.4） | 幾分鐘，跑完就丟 |
| **Staging** | 整合測試、驗收、正式上線前的演練 | 獨立的 Cloud SQL，規格小，放假資料或去識別化資料 | 長期存在 |
| **Production** | 真正的使用者 | 獨立的 Cloud SQL，開備份、PITR、刪除保護；有其他使用者後再開 HA | 長期存在 |

PR 預覽環境（每個 PR 部署一個 Cloud Run tagged revision）對這個專案的規模來說不需要，先不做。

### 8.2 環境隔離

**每個環境一個 GCP 專案**，例如 `kanban-stg`、`kanban-prod`。這是 GCP 的標準做法：

- IAM 權限天然分開：可以在 staging 擁有完整權限，在 prod 只給唯讀，部署只交給 CI 的服務帳號。
- 帳單、配額、Secret Manager 各自獨立，staging 的程式不可能讀到 prod 的連線字串。
- 誤刪 staging 的資源不會影響 prod。

**映像檔只存一份。** Artifact Registry 放在其中一個專案（或另開一個共用的 `kanban-artifacts` 專案），再授權每個環境的 Cloud Run 服務代理讀取：

```bash
# 對每個環境的專案執行一次；ENV_PROJECT_NUMBER 是該環境專案的編號
gcloud artifacts repositories add-iam-policy-binding $REPO \
  --location=$REGION \
  --member=serviceAccount:service-${ENV_PROJECT_NUMBER}@serverless-robot-prod.iam.gserviceaccount.com \
  --role=roles/artifactregistry.reader
```

**資料庫的分法：**

| 項目 | Staging | Production |
| :--- | :--- | :--- |
| 規格 | `db-f1-micro` | 先用 `db-f1-micro`，有其他使用者後改 `db-custom-1-3840` 以上 |
| 高可用 | 不開 | 有 SLA 需求時加上 `--availability-type=REGIONAL`（費用約加倍） |
| 備份 / PITR | 可以不開 | 開（4.3） |
| 省錢 | 晚上和週末可以排程停掉執行個體（`gcloud sql instances patch --activation-policy=NEVER`） | 不停機 |

**鐵則：正式資料不能原封不動複製到低層環境。** 真的需要拿 prod 資料來重現問題時，先跑去識別化腳本，處理使用者名稱、密碼雜湊和看板內容，再匯入 staging。

**設定與機密：**

- 程式碼不分環境，所有差異都由環境變數注入：`ASPNETCORE_ENVIRONMENT`、`ConnectionStrings__Default`、`GEMINI_API_KEY`、`INITIAL_ADMIN_PASSWORD`。
- `appsettings.json` 放共用的預設值；`appsettings.Development.json` 只給本機用。Staging 和 prod 的值都來自各自專案的 Secret Manager（4.4 的步驟在每個環境各做一次）。
- Staging 用 `ASPNETCORE_ENVIRONMENT=Staging`，行為要跟 Production 一致（例如同樣要求 `INITIAL_ADMIN_PASSWORD`、同樣關閉 CORS），只有開發環境才放寬。
- Gemini API Key 也要分環境，各自設定用量上限。

### 8.3 Schema 遷移

3.1 節的 `InitDb()` 用 `CREATE TABLE IF NOT EXISTS`，建立資料表沒有問題，但**之後要改欄位、加資料表時就不夠用了**。改成以下做法：

**1. 用 DbUp 管理版本化的 SQL 腳本。** 專案用的是原生 Npgsql（沒有 EF Core），所以選 DbUp（`dbup-postgresql` 套件）：直接寫 SQL，不必引入 ORM。

```
backend/src/KanbanStudio.Api/Migrations/
  0001_create_users_and_boards.sql
  0002_add_xxx.sql
```

- 腳本設成 embedded resource，依檔名順序執行。DbUp 會在資料庫建一張 `schemaversions` 表，記錄哪些腳本已經跑過。
- **已經套用到任何環境的腳本不能再修改**，要改就新增下一號腳本。
- 預設帳號的建立留在應用程式啟動時做（`INSERT ... ON CONFLICT DO NOTHING`），因為它需要讀 `INITIAL_ADMIN_PASSWORD`，不適合寫死在 SQL 腳本裡。

**2. 遷移跟應用程式分開執行。** 同一個映像檔加上 `--migrate` 參數時只跑遷移、跑完就結束；不加參數就正常啟動網站。部署時先用 **Cloud Run Job** 跑遷移，成功了才部署新版服務：

```bash
# 建立（或更新）遷移 Job，使用跟服務同一個映像檔
gcloud run jobs deploy kanban-migrate \
  --image=${IMAGE}@${DIGEST} \
  --region=$REGION \
  --service-account=$SA \
  --set-cloudsql-instances=$CONN_NAME \
  --set-secrets=ConnectionStrings__Default=kanban-db-conn:latest \
  --args=--migrate \
  --tasks=1 --max-retries=0

# 執行並等待結果；失敗就中止部署
gcloud run jobs execute kanban-migrate --region=$REGION --wait
```

只有一個 Job 在跑遷移，多個服務實例就不會同時改 schema。3.1 節的 advisory lock 仍可保留在預設帳號的初始化上，當作保險。

**3. Expand / Contract：schema 變更必須向後相容。** 部署期間新舊版程式會同時存在，回滾時也會跑回舊版，所以任何一次遷移後，**上一版程式必須仍能正常運作**。以「重新命名欄位」為例，要拆成三次發版：

1. **Expand**：新增新欄位，程式同時寫新舊兩個欄位。
2. **Migrate**：回填舊資料，程式改成讀新欄位。
3. **Contract**：確認穩定以後，下一次發版才刪掉舊欄位。

**4. 只前進，不倒退。** 回滾程式只要切流量，回滾資料庫卻可能遺失資料。所以不寫 down 腳本，出問題時用新的遷移腳本修正；真的嚴重時，用 PITR 還原（7.1）。

### 8.4 部署流程（GitHub Actions）

```
feature 分支 ──PR──► CI：建置 → 單元測試 → 整合測試（Testcontainers）
                         │
                     合併到 main
                         ▼
     建置映像檔一次，推到 Artifact Registry（標籤 = commit SHA，部署一律用 digest）
                         ▼
   Staging：跑遷移 Job → 部署 Cloud Run → 自動 smoke test（/api/health 等）
                         ▼
          人工核准（GitHub Environment「production」的 required reviewers）
                         ▼
   Prod：跑遷移 Job → 部署新 revision（不導流量）→ 10% 流量 → 觀察 → 100%
                         ▼
   出問題：update-traffic 切回上一個 revision（幾秒內完成）
```

**關鍵做法：**

- **Build once, deploy many**：prod 部署的必須是 staging 驗證過的**同一個映像檔 digest**，不重新建置。用 digest（`${IMAGE}@sha256:...`）而不是標籤部署，確保內容不會被覆蓋。
- **CI 不存放金鑰檔**：GitHub Actions 透過 **Workload Identity Federation** 換取 GCP 的臨時憑證（`google-github-actions/auth`），不建立服務帳號 JSON key。每個環境各一個部署用服務帳號，只授予 `roles/run.developer`、`roles/iam.serviceAccountUser`（對 `kanban-run`）和 Artifact Registry 的寫入權限。
- **GitHub Environments**：建立 `staging` 和 `production` 兩個 environment，各自存放專案 ID 等變數；`production` 設定 required reviewers，部署前要你按下核准。
- **分支策略**：trunk-based。`main` 隨時可以部署，功能都在短命的 feature branch 開發、透過 PR 合併。

**Canary 發布與回滾**（取代 5.5 節的直接部署）：

```bash
# 部署新 revision，先不導任何流量，並加上 canary 標籤（可用專屬網址先測）
gcloud run deploy kanban-studio --image=${IMAGE}@${DIGEST} --region=$REGION \
  --no-traffic --tag=canary

# 導 10% 流量給新版，觀察 Cloud Logging 的錯誤率
gcloud run services update-traffic kanban-studio --region=$REGION --to-tags=canary=10

# 沒問題就全部切過去
gcloud run services update-traffic kanban-studio --region=$REGION --to-latest

# 有問題就切回上一版
gcloud run services update-traffic kanban-studio --region=$REGION --to-revisions=<上一版 revision>=100
```

使用者很少的時候，10% 的流量可能根本沒有請求，canary 看不出什麼。這時可以省略 canary 步驟，部署後直接觀察，有問題就回滾。

### 8.5 基礎建設即程式碼（IaC）

4、5 節的 `gcloud` 指令適合第一次手動建置、了解每個資源的用途。**有第二個環境以後，應該改用 Terraform 管理**，否則 staging 和 prod 的設定會越來越不一樣：

```
infra/
  modules/kanban/          # Cloud SQL、Cloud Run、Secret、IAM、服務帳號
  envs/staging.tfvars      # 專案 ID、規格、最大實例數
  envs/production.tfvars
```

- Terraform state 存在 GCS bucket，並開啟版本控制。
- Secret 的**值**不放進 Terraform（會留在 state 裡），Terraform 只建立 secret 本身，值用 4.4 的指令另外寫入。
- 基礎建設的變更也走 PR：CI 跑 `terraform plan`，合併後才 `apply`。

### 8.6 分階段導入

不必一次做完。依專案規模逐步導入：

| 階段 | 內容 | 時機 |
| :--- | :--- | :--- |
| 1 | Local + CI（Testcontainers）+ Prod | 本計畫第 3～7 節，現在就做 |
| 2 | 導入 DbUp 與遷移 Job（8.3） | 越早越好：第一次需要改 schema 之前一定要完成 |
| 3 | GitHub Actions：PR 跑測試，`main` 自動部署到 prod（8.4，先不含 staging） | 手動部署開始覺得麻煩時 |
| 4 | 拆出 staging 專案、人工核准、canary、Terraform（8.2、8.4、8.5） | 有其他使用者、或出錯的代價變高時 |

**過渡期的省錢做法**：階段 4 之前如果就想要 staging，可以先讓 staging 跟 prod **共用同一個 Cloud SQL 執行個體，但使用不同的 database 和帳號**（例如 `kanban_stg` / `kanban_stg_user`），省下一份約 US$10–15 的固定成本。代價是隔離較弱：staging 的高負載會影響 prod，也無法在 staging 演練執行個體層級的變更（例如升級 PostgreSQL 版本）。

---

## 9. 成本估算（每月，粗估）

> 以下只是數量級參考，實際價格請用 [GCP Pricing Calculator](https://cloud.google.com/products/calculator) 以 `asia-east1` 試算。

| 項目 | 估算 |
| :--- | :--- |
| Cloud SQL `db-f1-micro` + 10 GB SSD + 備份 | 約 US$10–15，**是主要的固定成本**（不管有沒有人用都會計費） |
| Cloud Run（`min-instances=0`，低流量） | 免費額度內通常接近 0 |
| Cloud Run（`min-instances=1`） | 每月約多 US$10–40，依 CPU 計費模式而定 |
| Artifact Registry / Cloud Build / Secret Manager | 有免費額度，通常不到 US$1 |
| IAP | 不另外收費 |
| Gemini API | 依用量計費，**請務必設定上限** |
| Staging 環境（第 8 節，選用） | 獨立 Cloud SQL 約再加 US$10–15；跟 prod 共用執行個體則幾乎不增加 |
| Prod 開 HA（選用） | Cloud SQL 費用約加倍 |

---

## 10. 執行檢查清單

### 程式修改
- [ ] `DatabaseService` 改用 Npgsql，資料表改成 PostgreSQL 語法（3.1）
- [ ] `InitDb()` 加上 advisory lock 和 `ON CONFLICT`，初始密碼改讀 `INITIAL_ADMIN_PASSWORD`（3.1）
- [ ] `Program.cs` 註冊 `NpgsqlDataSource`，CORS 改成只在開發環境啟用（3.2）
- [ ] 調整 Dockerfile、`.env.example`（3.2）
- [ ] `docker-compose.yml` 加上 PostgreSQL，調整 start/stop 腳本（3.3）
- [ ] 測試改用 Testcontainers，新增並行初始化的測試，全部測試通過（3.4）

### GCP 基礎建設
- [ ] 啟用 API，建立 Artifact Registry（4.1、4.2）
- [ ] 建立 Cloud SQL 執行個體、資料庫與帳號（4.3）
- [ ] 建立三個 secret（4.4）
- [ ] 建立 Cloud Run 服務帳號並授權（4.5）
- [ ] 設定帳單預算警示與 Gemini 用量上限（7.3）

### 部署
- [ ] 建置映像檔並部署 Cloud Run（5.1、5.2）
- [ ] 啟用 IAP，加入允許的帳號（5.3）
- [ ] 完成 5.4 節的驗證
- [ ] 搬移現有資料並驗證（6）
- [ ] 寫好 `scripts/deploy-gcp.*` 部署腳本（5.5）

### 上線後
- [ ] 演練一次 Cloud SQL 還原（7.1）
- [ ] 設定告警（7.2）
- [ ] 實作真正的 API 驗證（[PLAN_ENTERPRISE.md](PLAN_ENTERPRISE.md) P0），之後再評估是否拿掉 IAP

### 多環境與 CI/CD（依 8.6 節分階段）
- [ ] 導入 DbUp，把現有資料表寫成 `0001` 腳本；映像檔支援 `--migrate` 參數（8.3）
- [ ] 建立遷移用 Cloud Run Job，部署流程改成「先遷移、再部署」（8.3）
- [ ] 設定 Workload Identity Federation 和 CI 部署用服務帳號（8.4）
- [ ] GitHub Actions：PR 跑測試，`main` 建置映像檔並自動部署（8.4）
- [ ] 建立 staging 專案（或先共用 Cloud SQL 執行個體），重做第 4 節的資源設定（8.2）
- [ ] GitHub Environments 設定 production 人工核准，加上 canary 發布（8.4）
- [ ] 用 Terraform 管理各環境的基礎建設（8.5）
