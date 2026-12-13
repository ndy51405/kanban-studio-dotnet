# GCP 部署紀錄：Cloud Run + Cloud SQL（`DEPLOY_GCP.md`）

這份文件記錄 Kanban Studio **實際部署到 Google Cloud 的完整過程**：從安裝 gcloud 開始，到可以用 Google 帳號登入網站為止。每一步都附上當時執行的指令，以及途中遇到的問題和解法。

- 規劃與設計理由請看 [PLAN_CLOUD.md](PLAN_CLOUD.md)。本文是照著它實際做一遍的紀錄，有幾處跟計畫不同（見[與計畫的差異](#與-plan_cloudmd-的差異)）。
- 想用互動式腳本部署的話，有 [scripts/setup-gcp.sh](../scripts/setup-gcp.sh)。這次沒有用它，所有指令都是手動在 PowerShell 執行。

## 部署結果

| 項目 | 值 |
| :--- | :--- |
| GCP 專案 | `kanban-prod-517109`（專案編號 `906210980840`） |
| 區域 | `asia-east1`（彰化） |
| 網址 | https://kanban-studio-906210980840.asia-east1.run.app |
| Cloud Run 服務 | `kanban-studio` |
| Cloud SQL 執行個體 | `kanban-db`（PostgreSQL 18，30 天免費試用） |
| 映像檔倉庫 | Artifact Registry `kanban` |
| 執行用服務帳號 | `kanban-run@kanban-prod-517109.iam.gserviceaccount.com` |
| Secret Manager | `kanban-db-conn`、`gemini-api-key`、`kanban-initial-password`、`jwt-signing-key` |
| 存取控管 | 公開網站，App 自己的 JWT 登入（見第 9 段）；原本的 IAP 改為可選 |

```mermaid
flowchart LR
    User["瀏覽器"] -->|"HTTPS + Google 登入"| IAP["IAP<br/>自訂 OAuth 用戶端"]
    IAP --> CR["Cloud Run<br/>kanban-studio"]
    CR -->|"/cloudsql/... socket"| SQL[("Cloud SQL<br/>kanban-db")]
    CR --> Gemini["Gemini API"]
    SM["Secret Manager"] -.環境變數.-> CR
```

## 環境

- Windows 11，所有指令都在 **Windows PowerShell 5.1** 執行。
- 每一段請在**同一個 PowerShell 視窗**裡跑完，有些指令會用到前面設定的變數。
- 指令裡的 `<你的 Google 帳號>` 請換成實際的 Gmail 地址。

## 前置條件：程式碼

部署前，程式碼要先能在 Cloud Run 上正常運作。對應的修改在 commit `04393d0`：

- **初始密碼**：預設帳號 `user` 的初始密碼改讀環境變數 `INITIAL_ADMIN_PASSWORD`。非開發環境沒設定時，程式拒絕啟動。
- **並行初始化**：Cloud Run 可能同時啟動多個實例。用 PostgreSQL 時，`DbInitializer` 會先取得 `pg_advisory_lock`，確保同一時間只有一個實例在建表和寫入預設資料。
- **CORS**：只在開發環境啟用。正式環境前後端同源，不需要。

另外，commit `21d5aeb` 加了 `.gitattributes`，讓 `.sh` 檔固定用 LF 換行，避免 Windows 上 bash 腳本壞掉。

---

## 第 1 段：安裝 gcloud CLI

```powershell
winget install --id Google.CloudSDK -e
```

裝完後**關掉 PowerShell 再開一個新的**，新視窗才讀得到 PATH。確認安裝成功：

```powershell
gcloud --version
```

當時的版本是 `Google Cloud SDK 595.0.0`。

## 第 2 段：登入、建立專案、綁定帳單

**登入**（會開瀏覽器，選要放專案的 Google 帳號，按「允許」）：

```powershell
gcloud auth login
```

**建立專案**：在主控台 https://console.cloud.google.com/projectcreate 建立。記下專案名稱下方的「專案 ID」（`kanban-prod-517109`），不是專案名稱。

**設定預設專案：**

```powershell
gcloud config set project kanban-prod-517109
```

**綁定帳單**：在 https://console.cloud.google.com/billing 把專案連結到帳單帳戶。確認有綁好，應該顯示 `True`：

```powershell
gcloud billing projects describe kanban-prod-517109 --format="value(billingEnabled)"
```

## 第 3 段：啟用 API、建立映像檔倉庫

依序是 Cloud Run、Cloud SQL、Artifact Registry、Cloud Build、Secret Manager、IAP：

```powershell
gcloud services enable run.googleapis.com sqladmin.googleapis.com artifactregistry.googleapis.com cloudbuild.googleapis.com secretmanager.googleapis.com iap.googleapis.com
```

```powershell
gcloud artifacts repositories create kanban --repository-format=docker --location=asia-east1
```

## 第 4 段：建立 Cloud SQL

### 實際做法：主控台的 30 天免費試用

這次的 Cloud SQL 是**從主控台用免費試用建立的**，不是用指令。試用的執行個體規格是固定的：

| 項目 | 試用執行個體（實際使用） |
| :--- | :--- |
| 版本 | Enterprise Plus |
| 規格 | `db-perf-optimized-N-8`（8 vCPU） |
| PostgreSQL | 18 |
| 硬碟 | 100 GB SSD |
| 自動備份 / 時間點還原 | 關 |
| 建立時間 | 2026-12-09，試用約在 **2027-01-08** 到期 |

> ⚠️ **試用到期前一定要處理。** 到期後會照 Enterprise Plus 的價格計費（8 vCPU 每月上千美元等級），或者被停用，以主控台上的試用說明為準。到期前要嘛降規格，要嘛搬到下面「用指令建立」的小台執行個體。

建好後打開刪除保護，避免誤刪：

```powershell
gcloud sql instances patch kanban-db --deletion-protection
```

### 不用試用時：用指令建立最小規格

這是 [PLAN_CLOUD.md](PLAN_CLOUD.md) 4.3 節的規格，每月約 US$10～15。約需 10～15 分鐘：

```powershell
gcloud sql instances create kanban-db --database-version=POSTGRES_17 --edition=ENTERPRISE --tier=db-f1-micro --region=asia-east1 --storage-type=SSD --storage-size=10GB --storage-auto-increase --backup-start-time=18:00 --enable-point-in-time-recovery --deletion-protection
```

> Cloud SQL 執行個體刪除後，**同一個名稱最多一週內不能再用**。重建時要換名字（例如 `kanban-pg`），後面指令裡的 `kanban-db` 也要跟著改。

### 建立資料庫、帳號與連線字串

以下兩種情況都要做。

**建立資料庫：**

```powershell
gcloud sql databases create kanban --instance=kanban-db
```

**產生隨機密碼**（只存在變數裡，不會顯示）：

```powershell
$b = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); $DbPassword = ($b | ForEach-Object { $_.ToString('x2') }) -join ''
```

**建立程式專用的資料庫帳號**（不讓網站用 `postgres` 管理員帳號）：

```powershell
gcloud sql users create kanban --instance=kanban-db --password=$DbPassword
```

**把連線字串存成 secret：**

```powershell
$Conn = gcloud sql instances describe kanban-db --format="value(connectionName)"; $f = New-TemporaryFile; [IO.File]::WriteAllText($f.FullName, "Host=/cloudsql/$Conn;Database=kanban;Username=kanban;Password=$DbPassword;Maximum Pool Size=5"); gcloud secrets create kanban-db-conn --data-file="$($f.FullName)"; Remove-Item $f; Remove-Variable DbPassword, b
```

- 連線字串先寫進暫存檔再上傳。**Windows PowerShell 用管線傳字串給 gcloud 時，會在結尾多加換行**，密碼就會壞掉。
- `Host=/cloudsql/...` 是 Cloud Run 在容器裡建立的 Unix socket 路徑，連線不經過公開網路。
- 要更新已經存在的 secret，把 `secrets create` 換成 `secrets versions add`。

## 第 5 段：Gemini 金鑰、初始密碼、服務帳號

請在**專案根目錄**執行。

**Gemini API Key**：直接讀本機 `.env` 裡的 `GEMINI_API_KEY`：

```powershell
$k = (Select-String -Path .env -Pattern '^GEMINI_API_KEY=(.*)$').Matches[0].Groups[1].Value.Trim("'`"", ' '); $f = New-TemporaryFile; [IO.File]::WriteAllText($f.FullName, $k); gcloud secrets create gemini-api-key --data-file="$($f.FullName)"; Remove-Item $f; Remove-Variable k
```

想讓雲端用另一把金鑰的話，改用這行手動輸入（輸入時不會顯示）：

```powershell
$s = Read-Host "Gemini API Key" -AsSecureString; $k = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)); $f = New-TemporaryFile; [IO.File]::WriteAllText($f.FullName, $k); gcloud secrets create gemini-api-key --data-file="$($f.FullName)"; Remove-Item $f; Remove-Variable k, s
```

**網站 `user` 帳號的初始密碼**（隨機產生）：

```powershell
$b = New-Object byte[] 18; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); $f = New-TemporaryFile; [IO.File]::WriteAllText($f.FullName, [Convert]::ToBase64String($b)); gcloud secrets create kanban-initial-password --data-file="$($f.FullName)"; Remove-Item $f; Remove-Variable b
```

**建立 Cloud Run 專用的服務帳號：**

```powershell
gcloud iam service-accounts create kanban-run --display-name="Kanban Cloud Run"
```

**授權它連 Cloud SQL：**

```powershell
gcloud projects add-iam-policy-binding kanban-prod-517109 --member=serviceAccount:kanban-run@kanban-prod-517109.iam.gserviceaccount.com --role=roles/cloudsql.client --condition=None
```

**授權它讀三個 secret：**

```powershell
foreach ($s in "kanban-db-conn","gemini-api-key","kanban-initial-password") { gcloud secrets add-iam-policy-binding $s --member=serviceAccount:kanban-run@kanban-prod-517109.iam.gserviceaccount.com --role=roles/secretmanager.secretAccessor }
```

## 第 6 段：建置映像檔並部署到 Cloud Run

**設定映像檔名稱**，用 commit SHA 當標籤，方便回滾：

```powershell
cd C:\Users\ndy51\projects\kanban-studio-dotnet; $Tag = git rev-parse --short HEAD; $Image = "asia-east1-docker.pkg.dev/kanban-prod-517109/kanban/kanban-studio:$Tag"; $Image
```

**用 Cloud Build 建置**（約 5～10 分鐘）。`.gitignore` 列出的檔案（`.env`、`node_modules` 等）不會上傳：

```powershell
gcloud builds submit --tag $Image .
```

**部署：**

```powershell
gcloud run deploy kanban-studio --image=$Image --region=asia-east1 --service-account=kanban-run@kanban-prod-517109.iam.gserviceaccount.com --port=8000 --add-cloudsql-instances=kanban-prod-517109:asia-east1:kanban-db "--set-secrets=ConnectionStrings__Default=kanban-db-conn:latest,GEMINI_API_KEY=gemini-api-key:latest,INITIAL_ADMIN_PASSWORD=kanban-initial-password:latest" --set-env-vars=ASPNETCORE_ENVIRONMENT=Production --cpu=1 --memory=512Mi --min-instances=0 --max-instances=3 --cpu-boost --no-allow-unauthenticated
```

> `--set-secrets` 那段**一定要用引號包起來**。PowerShell 會把沒加引號的逗號當成陣列分隔符號，三個 secret 就會被拆壞。

| 參數 | 作用 |
| :--- | :--- |
| `--port=8000` | 程式監聽 8000（Dockerfile 的 `ASPNETCORE_URLS=http://+:8000`），Cloud Run 預設是 8080 |
| `--add-cloudsql-instances` | 在容器裡建立 `/cloudsql/...` socket 連到資料庫 |
| `--set-secrets` | 把三個 secret 變成環境變數 |
| `--min-instances=0` | 沒流量時縮到 0，不花錢；閒置後第一次開啟要等幾秒 |
| `--no-allow-unauthenticated` | 先不讓任何人連進來，下一段用 IAP 開放 |

部署成功時的輸出：

```
Service [kanban-studio] revision [kanban-studio-00001-f68] has been deployed and is serving 100 percent of traffic.
Service URL: https://kanban-studio-906210980840.asia-east1.run.app
```

Cloud Run 日誌確認程式有取得 advisory lock、建表、寫入 `user` 與預設看板，並監聽在 8000 port。

## 第 7 段：啟用 IAP，只讓指定的 Google 帳號進來

這一段花最多時間，因為**專案沒有放在組織（Google Workspace）底下**。

### 7.1 指令部分

**建立 IAP 的服務代理帳號**（第一次會要求安裝 `beta` 元件，輸入 `Y`）：

```powershell
gcloud beta services identity create --service=iap.googleapis.com --project=kanban-prod-517109
```

**在服務上啟用 IAP**（沒有組織的專案，這步可能失敗，見 7.2）：

```powershell
gcloud run services update kanban-studio --region=asia-east1 --iap
```

**允許 IAP 呼叫 Cloud Run 服務：**

```powershell
gcloud run services add-iam-policy-binding kanban-studio --region=asia-east1 --member=serviceAccount:service-906210980840@gcp-sa-iap.iam.gserviceaccount.com --role=roles/run.invoker
```

**把你的帳號加進 IAP 允許名單**（要開放給別人時，換帳號再跑一次）：

```powershell
gcloud iap web add-iam-policy-binding --resource-type=cloud-run --service=kanban-studio --region=asia-east1 --member=user:<你的 Google 帳號> --role=roles/iap.httpsResourceAccessor
```

### 7.2 問題一：`Error: Forbidden ... does not have permission to get URL /`

**原因**：IAP 實際上沒有在服務上啟用（`--iap` 那步沒成功），請求直接打到 Cloud Run。Cloud Run 要求呼叫者有 `run.invoker`，瀏覽器沒有，所以回 403。這個錯誤頁是 Cloud Run 的，不是 IAP 的登入頁。

**確認方式**：輸出裡沒有 `run.googleapis.com/iap-enabled: "true"`，就代表 IAP 沒有啟用：

```powershell
gcloud run services describe kanban-studio --region=asia-east1 --format=json | Select-String iap
```

**解法**：從主控台啟用。開 Cloud Run 服務的「安全性」分頁（https://console.cloud.google.com/run/detail/asia-east1/kanban-studio/security?project=kanban-prod-517109 ），勾選 Identity-Aware Proxy (IAP) 並儲存。官方文件也提到，沒有組織的專案第一次啟用 IAP 可能需要從主控台設定。

### 7.3 問題二：`Error code 11`

**原因**：IAP 預設用 Google 代管的 OAuth 用戶端，而它**只讓同一個組織的使用者登入**。這個專案沒有組織，所以個人 Gmail 登不進去。IAP FAQ 對 error code 11 的說明是「OAuth 用戶端 ID 設定不正確」。

**解法**：建立自訂 OAuth 用戶端，並套用到 IAP。

1. **設定 Branding（OAuth 同意畫面）**：開 https://console.cloud.google.com/auth/branding?project=kanban-prod-517109
   - 應用程式名稱：`Kanban Studio`
   - 支援 email、聯絡 email：自己的帳號
   - 目標對象：**外部**（External）。沒有組織時只能選這個。
2. **加入測試使用者**：開 https://console.cloud.google.com/auth/audience?project=kanban-prod-517109 ，把自己的帳號加為測試使用者。外部應用程式在「測試中」狀態時，只有測試使用者能登入。
3. **建立 OAuth 用戶端**：開 https://console.cloud.google.com/apis/credentials?project=kanban-prod-517109
   - 「建立憑證」→「OAuth 用戶端 ID」→ 類型選「網頁應用程式」。
   - 在「已授權的重新導向 URI」加上下面這個網址，`<用戶端ID>` 換成實際的用戶端 ID（以 `906210980840-` 開頭）：
     ```
     https://iap.googleapis.com/v1/oauth/clientIds/<用戶端ID>:handleRedirect
     ```
4. **套用到 IAP**：在 IAP 主控台的設定頁按「儲存」時，**設定沒有存進去**（IAP 仍然用代管用戶端），所以改用指令直接套用。下面這行會先問用戶端 ID，再問密鑰（輸入時不顯示），設定檔用完立刻刪除：

   ```powershell
   $id = Read-Host "Client ID"; $s = Read-Host "Client secret" -AsSecureString; $sec = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)); $f = Join-Path $env:TEMP "iap-oauth-$([guid]::NewGuid()).yaml"; [IO.File]::WriteAllText($f, "accessSettings:`n  oauthSettings:`n    clientId: $id`n    clientSecret: $sec`n"); gcloud iap settings set $f --project=kanban-prod-517109 --resource-type=cloud-run --region=asia-east1 --service=kanban-studio; Remove-Item $f; Remove-Variable id, s, sec
   ```

### 7.4 問題三：用戶端密鑰看不到完整內容

**原因**：Google 現在**只在建立當下完整顯示一次用戶端密鑰**，之後只顯示遮住的版本。

**解法**：在 OAuth 用戶端的頁面按「新增密鑰」（Add secret），新的密鑰會完整顯示一次，複製後拿去跑 7.3 的指令。確認登入正常後，舊的那組可以停用或刪除。

### 7.5 確認 IAP 用的是自訂用戶端

未登入時，網址會 302 跳轉到 Google 登入頁。跳轉網址裡的 `client_id` 應該要以專案編號 `906210980840-` 開頭。以 `369001918367-` 開頭的是 Google 代管的用戶端，代表還沒套用成功：

```powershell
$h = curl.exe -s -o NUL -D - https://kanban-studio-906210980840.asia-east1.run.app/; ($h | Select-String '^location:') -replace '.*client_id=([^&-]+).*','$1'
```

## 第 8 段：驗證

1. 用**無痕視窗**開 https://kanban-studio-906210980840.asia-east1.run.app ，先用 Google 帳號登入。可能會出現「Google 尚未驗證這個應用程式」，這是自己的應用程式，按「繼續」。
2. 用 `user` 和初始密碼登入看板。查詢初始密碼：
   ```powershell
   gcloud secrets versions access latest --secret=kanban-initial-password
   ```
3. 確認看板能編輯，重新整理後資料還在，AI 聊天也能回話。
4. 查看錯誤日誌：
   ```powershell
   gcloud run services logs read kanban-studio --region=asia-east1 --limit=50
   ```

IAP 有問題時，可以用本機代理繞過 IAP，直接連到服務（用你自己的 gcloud 憑證）。執行後開 http://localhost:8080 ：

```powershell
gcloud run services proxy kanban-studio --region=asia-east1 --project=kanban-prod-517109
```

---

## 第 9 段：拿掉 IAP，改由 JWT 登入保護（公開網站）

程式加上 JWT 驗證、多租戶和註冊之後，網站改成公開，任何人都能打開登入頁，資料由 App 自己的登入保護。Terraform 的對應修改：`iap_enabled` 預設 `false`、開放 `allUsers` 呼叫、新增 secret `jwt-signing-key`（環境變數 `Jwt__SigningKey`）。

新版程式在正式環境**沒有 `Jwt__SigningKey` 就拒絕啟動**，所以要照下面的順序做，避免公開時跑的還是沒有驗證的舊版。以下在 `infra/terraform` 目錄、同一個 PowerShell 視窗執行。

**1. 產生隨機金鑰，建立 secret**（跟第 5 段一樣先寫暫存檔，避免多出換行）。secret 和值都用 gcloud 建立，值不會經過 Terraform：

```powershell
$Key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48)); [IO.File]::WriteAllText("$env:TEMP\jwt.txt", $Key)
```

```powershell
gcloud secrets create jwt-signing-key --replication-policy=automatic --data-file="$env:TEMP\jwt.txt" --project=kanban-prod-517109; Remove-Item "$env:TEMP\jwt.txt"
```

**2. 把環境變數加到服務上，IAP 暫時保留**：

```powershell
$env:GOOGLE_OAUTH_ACCESS_TOKEN = gcloud auth print-access-token
```

```powershell
terraform plan -var=iap_enabled=true "-out=tf.plan"
```

plan 應該是 `1 to import, 1 to add, 1 to change, 0 to destroy`：匯入 `jwt-signing-key`、新增 `kanban-run` 讀取它的權限、Cloud Run 多一個 `Jwt__SigningKey`（`will be updated in-place`），另外 IAP 綁定在 state 裡搬到 `iap_invoker[0]`（`has moved to`，不會變動）。確認後套用：

```powershell
terraform apply tf.plan
```

**3. 合併 PR**，CI 部署新版。啟動時 migration 會自動處理資料庫：

- `InitialCreate` 先刪掉舊的 `users`、`boards`（之前用 `EnsureCreated` 建的，只有示範資料），再用 migration 重建。
- `AddTenants` 建立 `tenants` 資料表。
- 預設帳號 `user`（密碼是 `kanban-initial-password`）重新建立，擁有自己的租戶。

**4. 拿掉 IAP、公開網站：**

```powershell
terraform apply
```

plan 應該是 `1 to add, 1 to change, 2 to destroy`：Cloud Run 的 `iap_enabled` 改成 `false`、刪掉 IAP 的兩個綁定、新增 `allUsers` 的 `run.invoker`。

**5. 準備面試用帳號**：打開網站按 **Create an account** 註冊。每個帳號都有自己的租戶和一份全新的範例看板，彼此看不到對方的資料。示範完可以按 **Reset to sample** 還原看板。

**防濫用**：登入和註冊每個 IP 每分鐘最多 10 次，AI 對話每個租戶每分鐘最多 10 次（`RateLimiting:AuthPerMinute`、`RateLimiting:ChatPerMinute`，每個實例分開計算）。Gemini 金鑰仍建議在 Google AI Studio 設用量上限。

要改回只有指定帳號能進來，在 `terraform.tfvars` 設 `iap_enabled = true` 和 `iap_members` 再 apply。

## 之後更新網站

改完程式並 commit 之後，在專案根目錄執行。設定、secret、IAP 都會沿用上一版：

```powershell
$Tag = git rev-parse --short HEAD; $Image = "asia-east1-docker.pkg.dev/kanban-prod-517109/kanban/kanban-studio:$Tag"
```

```powershell
gcloud builds submit --tag $Image .
```

```powershell
gcloud run deploy kanban-studio --image=$Image --region=asia-east1
```

**回滾**：先列出所有 revision，再把流量切回上一版：

```powershell
gcloud run revisions list --service=kanban-studio --region=asia-east1
```

```powershell
gcloud run services update-traffic kanban-studio --region=asia-east1 --to-revisions=<revision 名稱>=100
```

**只開放給指定的人（IAP 模式）**：

1. 把對方加進 IAP 允許名單（7.1 最後一個指令，換成對方的帳號）。
2. OAuth 應用程式還在「測試中」的話，也要把對方加為測試使用者。

## 待辦事項

- [ ] **Cloud SQL 試用約在 2027-01-08 到期**：到期前降規格，或搬到 `db-f1-micro` 的執行個體。試用執行個體沒開自動備份，重要資料要注意。
- [ ] 設定帳單預算警示（https://console.cloud.google.com/billing/budgets ，例如 US$30，50%／90%／100% 通知）。
- [ ] 在 Google AI Studio 幫雲端用的 Gemini 金鑰設定用量上限。
- [ ] 停用或刪除 OAuth 用戶端最早那組沒在用的密鑰。
- [x] 導入 EF Core Migrations 取代 `EnsureCreated`。
- [x] 實作真正的 API 驗證（JWT），並改成多租戶（第 9 段）。

## 與 PLAN_CLOUD.md 的差異

| 項目 | PLAN_CLOUD.md | 實際部署 |
| :--- | :--- | :--- |
| 部署方式 | bash 指令 / Cloud Shell | Windows PowerShell，手動逐步執行 |
| Cloud SQL | `db-f1-micro`、PostgreSQL 17、開備份 | 30 天免費試用（Enterprise Plus、N-8、PostgreSQL 18、無備份） |
| 資料層 | 原生 Npgsql、規劃用 DbUp | EF Core + Npgsql，啟動時自動套用 EF Core Migrations |
| IAP | 用 Google 代管的 OAuth 用戶端 | 專案沒有組織，必須改用**自訂 OAuth 用戶端** |
| 傳 secret 的方式 | 用管線傳給 `gcloud` | 先寫暫存檔再上傳，避免 PowerShell 多加換行 |
| 資料搬移（SQLite → PostgreSQL） | 第 6 節 | 沒有做，雲端從空資料庫開始 |
