# Terraform：Kanban Studio 的 GCP 資源

這裡用 Terraform 管理 [docs/DEPLOY_GCP_LOG.md](../../docs/DEPLOY_GCP_LOG.md) 裡手動建立的資源，以及 CI/CD 需要的 Workload Identity 設定。

| 檔案 | 管理的資源 |
| :--- | :--- |
| `apis.tf` | 需要的 GCP API |
| `registry.tf` | Artifact Registry `kanban`，清除政策：保留最新 10 個映像檔 |
| `database.tf` | Cloud SQL `kanban-db`（試用機）、`kanban-pg`（搬遷目標），兩者各有資料庫 `kanban`；`kanban-db` 的使用者 `kanban` |
| `secrets.tf` | 4 個 secret 的容器（含 JWT 簽章金鑰），以及 `kanban-run` 的讀取權限 |
| `run.tf` | 服務帳號 `kanban-run`、Cloud Run `kanban-studio` |
| `iap.tf` | `iap_enabled` 時：IAP 呼叫 Cloud Run 的權限、可以登入的帳號；關閉時：開放 `allUsers` 呼叫 |
| `cicd.tf` | GitHub Actions 用的 `github-deployer`、Workload Identity Pool 與 Provider |
| `moved.tf` | IAP 綁定改成可選時的 state 搬移紀錄 |
| `imports.tf` | 納入手動建立的 `jwt-signing-key`（值不經過 Terraform），套用後就不再有作用 |

## 刻意不交給 Terraform 管的東西

- **secret 的值**：只管 secret 本身，值用 `gcloud secrets versions add` 手動加入。這樣密碼和金鑰不會出現在 Terraform state 裡。
- **資料庫使用者的密碼**：只確認 `kanban` 使用者存在，密碼只存在 `kanban-db-conn` 裡。
- **Cloud Run 的映像檔**：每次合併由 CI 部署新映像檔，Terraform 忽略這個欄位。其他設定（secret、Cloud SQL、資源、擴展）都以 Terraform 為準。
- **IAP 的自訂 OAuth 用戶端**：裡面有用戶端密鑰，維持用 `gcloud iap settings set` 設定。
- **IAP 開關與允許名單**：寫在 `terraform.tfvars`，這個檔案不 commit，避免把 email 放進 repo。預設不開 IAP（公開網站）。

## 第一次使用

以下指令在 PowerShell 執行。winget 裝完 Terraform 後要**開一個新的 PowerShell 視窗**，才找得到 `terraform`。

**1. 建立存放 state 的 bucket**（只做一次）：

```powershell
gcloud storage buckets create gs://kanban-prod-517109-tfstate --project=kanban-prod-517109 --location=asia-east1 --uniform-bucket-level-access --public-access-prevention
```

```powershell
gcloud storage buckets update gs://kanban-prod-517109-tfstate --versioning
```

開啟版本控制後，state 被改壞時可以還原到舊版。

**2. 設定 IAP 允許名單**：

```powershell
cd C:\Users\ndy51\projects\kanban-studio-dotnet\infra\terraform; Copy-Item terraform.tfvars.example terraform.tfvars
```

打開 `terraform.tfvars`，把 `you@example.com` 換成你的 Google 帳號。

**3. 給 Terraform 用你的 gcloud 身分**（token 約 1 小時後過期，過期再跑一次）：

```powershell
$env:GOOGLE_OAUTH_ACCESS_TOKEN = gcloud auth print-access-token
```

**4. 初始化、預覽、套用**：

```powershell
terraform init
```

```powershell
terraform plan "-out=tf.plan"
```

```powershell
terraform apply tf.plan
```

第一次的 plan 是 `23 to import, 8 to add, 1 to change, 0 to destroy`（2026-12-11 已套用；當時的 import 區塊之後已刪除）：

- **import 23**：手動建立的資源，匯入後設定完全不變。
- **add 8**：CI/CD 用的 `github-deployer`、它的 3 個權限、Workload Identity Pool 與 Provider、允許 GitHub 使用它的綁定，以及啟用 `sts.googleapis.com`。
- **change 1**：Artifact Registry 加上清除政策，**套用後會刪除最新 10 個以外的舊映像檔**。

如果 Cloud SQL 或 Cloud Run 出現 `will be updated` 或 `must be replaced`，先不要套用，代表有人在主控台改過設定。

## 之後怎麼改

改 `.tf` 檔，跑 `plan` 確認差異，再 `apply`。試用機 `kanban-db` 不能直接降規格，資料要搬到 `kanban-pg`，步驟見 [DB_MIGRATION_PLAN.md](../../docs/DB_MIGRATION_PLAN.md)。Cloud Run 服務使用的 `kanban-db-conn` 版本由 `db_conn_version` 變數固定，改這個變數就會切換資料庫。

`kanban-db` 和 `kanban-pg` 都設了 `prevent_destroy`，Terraform 不會刪除它們。真的要刪除時，要先拿掉這一行。
