# 雲端 IAM 權限新手教學（`IAM_TUTORIAL.md`）

這份文件用本專案的真實配置，教雲端新手看懂 IAM（Identity and Access Management，Google Cloud 決定「誰能對什麼東西做什麼事」的權限系統）。讀者不需要先有雲端經驗。

> **本文的資料範圍**：作者（Claude）在 2026-12-25 依 repo 裡的 Terraform、GitHub Actions workflow 和部署紀錄整理出本文，沒有登入 GCP 主控台核對。線上設定如果被人手動改過，就會跟本文不同。[第 8 節](#8-repo-裡看不到的權限)列出 repo 看不到的部分，[第 9 節](#9-自己動手核對線上設定)提供核對指令。

## 1. 先看結論

本專案有三種「身分」會用到 GCP 權限，另外網站對所有人公開：

| 誰 | 用途 | 能做什麼 |
| :--- | :--- | :--- |
| `kanban-run`（服務帳號） | 網站程式執行時的身分 | 連資料庫、讀 4 個機密 |
| `github-deployer`（服務帳號） | GitHub Actions 自動部署時的身分 | 推映像檔、部署 Cloud Run、指定網站以 `kanban-run` 執行 |
| Andy 的 Google 帳號 | 手動管理和執行 Terraform | 管理整個專案（實際角色沒有寫在 repo 裡） |
| `allUsers`（網路上的任何人） | 瀏覽網站 | 只能呼叫網站，碰不到資料庫、機密和其他 GCP 資源 |

```mermaid
flowchart LR
    Visitor["任何訪客<br/>allUsers"] -->|"run.invoker"| Run["Cloud Run<br/>kanban-studio"]
    Run -.->|"以這個身分執行"| RunSA(["服務帳號<br/>kanban-run"])
    RunSA -->|"cloudsql.client"| SQL[("Cloud SQL<br/>kanban-db")]
    RunSA -->|"secretAccessor"| SM["Secret Manager<br/>4 個機密"]

    GH["GitHub Actions<br/>main 分支"] -->|"workloadIdentityUser"| DepSA(["服務帳號<br/>github-deployer"])
    DepSA -->|"artifactregistry.writer"| AR["Artifact Registry<br/>kanban"]
    DepSA -->|"run.developer"| Run
    DepSA -->|"serviceAccountUser"| RunSA
```

圖中的實線箭頭是權限，箭頭上的文字是角色名稱。虛線表示 Cloud Run 執行時使用的身分。

## 2. IAM 的基本觀念

IAM 的每一條授權都在回答同一句話：**「誰」可以用「什麼角色」對「哪個資源」做事**。

我們可以把 GCP 專案想成一棟辦公大樓：

| IAM 術語 | 大樓比喻 | 本專案的例子 |
| :--- | :--- | :--- |
| Principal（主體，被授權的對象） | 持有門禁卡的人 | `kanban-run` |
| Permission（權限，一個最小的動作） | 打開某一扇門 | `secretmanager.versions.access` |
| Role（角色，一組權限的集合） | 一種門禁卡，例如「會計卡」 | `roles/secretmanager.secretAccessor` |
| Resource（資源，被保護的東西） | 房間 | 機密 `gemini-api-key` |
| Binding（綁定，把角色發給主體的紀錄） | 發卡登記 | 「`kanban-run` 可以讀 `gemini-api-key`」 |

新手還需要知道四個規則：

1. **IAM 預設拒絕。** 沒有人發卡給某個主體，該主體就什麼都不能做。
2. **管理者發的是角色，不是單一權限。** 角色名稱以 `roles/` 開頭。
3. **權限會往下繼承**（在上層資源授權，下層資源也會生效）。管理者如果在「專案」層級授權，專案裡的同類資源全都適用；管理者如果只在「某一個機密」上授權，就只有那個機密適用。
4. **權限只會累加。** 只要任何一層的綁定允許，該主體就能做這件事。

這些規則帶出一個重要原則：最小權限原則（least privilege，每個身分只拿到完成工作所需的權限）。這樣某個身分被盜用時，損害範圍才會小。

### 什麼是服務帳號？

服務帳號（service account，給程式而不是真人使用的 Google 帳號）讓程式也有自己的身分。服務帳號的名稱長得像 email：

```
kanban-run@kanban-prod-517109.iam.gserviceaccount.com
└─帳號名稱─┘ └───專案 ID───┘
```

服務帳號有一個容易混淆的地方：它**既是主體，也是資源**。

- 服務帳號是主體時，管理者授權「`kanban-run` 可以讀機密」。
- 服務帳號是資源時，管理者授權「`github-deployer` 可以使用 `kanban-run`」。

第 4、5 節會用到第二種情況。

## 3. `kanban-run`：網站執行時的身分

Cloud Run（Google 代管的容器執行服務）執行網站時，網站程式以 `kanban-run` 的身分呼叫 GCP。本專案特地建立這個帳號，網站就不必使用權限可能過大的預設服務帳號。

`kanban-run` 有 5 條授權：

| 角色 | 授權範圍 | 白話說明 | 定義位置 |
| :--- | :--- | :--- | :--- |
| `roles/cloudsql.client` | 整個專案 | `kanban-run` 可以連線到專案裡的 Cloud SQL 執行個體 | [run.tf](../infra/terraform/run.tf) |
| `roles/secretmanager.secretAccessor` | 機密 `kanban-db-conn` | `kanban-run` 可以讀資料庫連線字串 | [secrets.tf](../infra/terraform/secrets.tf) |
| 同上 | 機密 `gemini-api-key` | `kanban-run` 可以讀 Gemini 金鑰 | 同上 |
| 同上 | 機密 `jwt-signing-key` | `kanban-run` 可以讀 JWT 簽章金鑰 | 同上 |
| 同上 | 機密 `kanban-initial-password` | `kanban-run` 可以讀舊的初始密碼（正式環境的程式已不再使用） | 同上 |

### 機密怎麼進到程式裡？

Secret Manager（Google 保管密碼和金鑰的服務）存放機密的值。Cloud Run 每次啟動實例（instance，一份正在執行的容器）時，會用 `kanban-run` 的身分讀出 3 個機密，再放進環境變數（程式啟動時可以讀到的設定值）：

| 環境變數 | 來源機密 |
| :--- | :--- |
| `ConnectionStrings__Default` | `kanban-db-conn` |
| `GEMINI_API_KEY` | `gemini-api-key` |
| `Jwt__SigningKey` | `jwt-signing-key` |

`kanban-run` 如果沒有讀取權限，實例就無法啟動。因此 [run.tf](../infra/terraform/run.tf) 用 `depends_on` 要求 Terraform 先建立讀取權限，再更新 Cloud Run。

這裡的授權範圍是「每個機密各自授權」，不是整個專案。日後有人在專案裡新增其他機密，`kanban-run` 不會自動讀得到。

### 連資料庫要過兩道門

`cloudsql.client` 只讓 `kanban-run` **建立連線**，不代表它能讀資料。網站要讀到資料，需要依序通過兩道檢查：

1. **IAM 檢查**：Cloud SQL 確認 `kanban-run` 有 `cloudsql.client`。
2. **資料庫登入**：PostgreSQL 確認帳號 `kanban` 和密碼正確。這組帳號密碼放在 `kanban-db-conn` 裡，由 PostgreSQL 自己管理，跟 IAM 無關。

[database.tf](../infra/terraform/database.tf) 有打開 `cloudsql.iam_authentication`（讓 IAM 身分不用密碼就能登入資料庫的功能）。不過 repo 裡沒有建立 IAM 資料庫使用者，網站目前仍然用密碼登入。

### `kanban-run` 不能做什麼？

依照 repo 的授權，`kanban-run` 不能部署新版本、不能修改 IAM、不能改寫機密，也不能刪除資料庫執行個體。攻擊者即使控制了網站程式，也拿不到這些能力。但是攻擊者仍然可以讀到上面的機密，並用網站的資料庫帳號存取資料。

> 網站呼叫 Gemini 時使用 API 金鑰（一串代表呼叫者的密碼），不是 IAM 角色，所以 `kanban-run` 沒有任何 AI 相關角色。

## 4. `github-deployer`：自動部署的身分

GitHub Actions（GitHub 的自動化執行服務）在程式碼合併進 `main` 後，會用 `github-deployer` 的身分部署網站。[cicd.tf](../infra/terraform/cicd.tf) 給它 3 條授權：

| 角色 | 授權範圍 | 白話說明 | 部署時的用途 |
| :--- | :--- | :--- | :--- |
| `roles/artifactregistry.writer` | 映像檔倉庫 `kanban` | `github-deployer` 可以讀取和上傳映像檔，不能刪除 | 推送新版映像檔 |
| `roles/run.developer` | 整個專案 | `github-deployer` 可以讀取、更新和刪除 Cloud Run 資源，不能修改 Cloud Run 的 IAM 設定 | 執行 `gcloud run deploy` |
| `roles/iam.serviceAccountUser` | 服務帳號 `kanban-run` | `github-deployer` 可以指定服務以 `kanban-run` 執行 | 讓新版網站繼續使用 `kanban-run` |

Artifact Registry（Google 存放容器映像檔的倉庫）裡的映像檔（image，打包好的程式和執行環境）就是每次部署的內容。

### 為什麼需要 `serviceAccountUser`？

這個角色包含 `iam.serviceAccounts.actAs`（允許把某個服務帳號掛到資源上的權限）。GCP 用這項檢查防止「借殼升級」：假如沒有這項檢查，任何能部署的人都可以部署一支程式，並讓程式以高權限帳號執行。

本專案只在 `kanban-run` 這一個服務帳號上授權，所以 `github-deployer` 不能靠這條授權冒用其他服務帳號。

### 間接權限：新手最容易漏看的地方

`github-deployer` 沒有直接讀取機密的權限。但是它可以部署任意程式，並讓程式以 `kanban-run` 執行，而那支程式讀得到機密。所以 **`github-deployer` 間接擁有 `kanban-run` 的所有能力**。

這是自動部署的正常代價，不是設定錯誤。它代表的意義是：誰能把程式碼合併進 `main`，誰就間接能碰到正式環境的機密。因此 `main` 分支的保護也是雲端權限的一部分（見第 5 節）。

## 5. GitHub 如何不用密碼就登入 GCP？

傳統做法是管理者下載服務帳號金鑰（一個 JSON 檔，拿到的人就能冒充該帳號），再存進 GitHub。這種金鑰外洩後，在管理者撤銷之前通常都能使用。

本專案改用 Workload Identity Federation（簡稱 WIF，讓 GCP 信任外部系統簽發的身分證明，再換成短期憑證）。GitHub 上沒有存放任何 GCP 金鑰。

我們可以把流程想成訪客換證：GitHub 開一張「在職證明」，GCP 櫃台檢查後，發一張很快過期的臨時門禁卡。

```mermaid
sequenceDiagram
    participant GA as GitHub Actions
    participant GO as GitHub OIDC
    participant WIF as GCP Workload Identity
    participant SA as github-deployer
    participant GCP as Artifact Registry / Cloud Run

    GA->>GO: 請求身分證明
    GO-->>GA: OIDC token（寫明 repo 和分支）
    GA->>WIF: 出示 OIDC token
    WIF->>WIF: 檢查 repo 和 main 分支
    WIF-->>GA: 聯合身分 token
    GA->>SA: 請求以 github-deployer 身分操作
    SA->>SA: 檢查 workloadIdentityUser
    SA-->>GA: 短期 access token
    GA->>GCP: 推映像檔、部署
```

圖中的 OIDC token（OpenID Connect token，GitHub 簽名的短期身分證明）由 GitHub 簽發，因此其他人無法偽造。

### 四道關卡

| 關卡 | 設定 | 檢查內容 |
| :--- | :--- | :--- |
| 1. Workflow 權限 | [ci-cd.yml](../.github/workflows/ci-cd.yml) 的 `id-token: write` | 只有 `deploy` job 可以向 GitHub 要 OIDC token |
| 2. 信任的簽發者 | Provider `github-repo` 的 `issuer_uri` | Token 必須由 GitHub Actions 簽發 |
| 3. 屬性條件 | Provider 的 `attribute_condition` | Repo 必須是 `ndy51405/kanban-studio-dotnet`，分支必須是 `main` |
| 4. 使用服務帳號的權限 | `github-deployer` 上的 `roles/iam.workloadIdentityUser` | 只有來自這個 repo 的身分可以使用 `github-deployer` |

Workload Identity Pool（放置外部身分的容器，本專案的叫 `github`）和 Provider（描述要信任哪個外部系統的設定，本專案的叫 `github-repo`）都定義在 [cicd.tf](../infra/terraform/cicd.tf)。

第 4 關的主體寫成 `principalSet://.../attribute.repository/ndy51405/kanban-studio-dotnet`。`principalSet`（符合某個條件的一群外部身分）在這裡代表「所有來自這個 repo 的 token」。

PR 階段的 workflow 不會部署。即使有人在 PR 裡修改 workflow 來要 token，那個 token 的分支也不是 `main`，第 3 關會拒絕它。

### `main` 分支目前的保護

GitHub 上的規則集（ruleset，GitHub 限制分支操作的設定）`protected-main` 目前是啟用狀態。這項資料是作者在 2026-12-25 直接從 GitHub 查到的：

- `main` 不能被刪除，也不能被 force push（強制覆寫歷史）。
- 所有修改都必須透過 PR，而且沒有人可以繞過規則集。
- PR 需要的核准人數是 0，規則集也沒有要求 CI 測試通過才能合併。測試失敗時，`deploy` job 仍然不會執行，因為它依賴兩個測試 job。

### GitHub 自己的權限

Workflow 裡的 `permissions` 控制的是 GitHub 的權限，不是 GCP IAM。所有 job 預設只有 `contents: read`（讀取程式碼），`deploy` job 多了 `id-token: write`。後者只允許 job 索取身分證明，不會讓 job 修改 repo。

## 6. 誰能打開網站？

[iap.tf](../infra/terraform/iap.tf) 用變數 `iap_enabled` 切換兩種模式。預設值是 `false`，也就是公開網站。

IAP（Identity-Aware Proxy，擋在網站前面、先檢查 Google 帳號的 Google 服務）只在第二種模式啟用：

| | 公開模式（預設） | IAP 模式（`iap_enabled = true`） |
| :--- | :--- | :--- |
| 誰能呼叫 Cloud Run | `allUsers` 有 `roles/run.invoker` | 只有 IAP 的服務代理有 `roles/run.invoker` |
| 誰能通過 IAP | 不適用 | `iap_members` 名單有 `roles/iap.httpsResourceAccessor` |
| 誰保護資料 | 網站自己的 JWT 登入 | IAP 加上網站自己的 JWT 登入 |

- `roles/run.invoker` 的意思是「可以呼叫 Cloud Run 服務」。`allUsers` 是 GCP 的特殊主體，代表網路上的任何人，包含沒有登入的人。
- 服務代理（service agent，Google 建立並管理、讓 GCP 服務代替你做事的帳號）在這裡是 `service-906210980840@gcp-sa-iap.iam.gserviceaccount.com`。IAP 檢查完訪客之後，由它呼叫網站。

### 公開網站安全嗎？

`allUsers` 看起來可怕，但是它只有「敲網站大門」的權限。訪客要看到看板資料，仍然必須通過網站的登入。

讀者需要分清楚兩套權限系統：

| | GCP IAM | 網站自己的登入 |
| :--- | :--- | :--- |
| 管理對象 | GCP 資源，例如資料庫執行個體和機密 | 看板資料 |
| 身分 | Google 帳號、服務帳號 | 網站註冊的帳號 |
| 檢查者 | Google Cloud | 後端程式 |
| 憑證 | Google 簽發的 token | JWT（JSON Web Token，網站簽發的登入憑證） |

網站使用者不會因為註冊帳號而得到任何 GCP 權限。

## 7. 權限由誰設定？

Terraform（用程式碼描述並建立雲端資源的工具）管理前面提到的所有綁定。管理者修改 `.tf` 檔案，先執行 `terraform plan` 預覽，再執行 `terraform apply` 套用。

- **執行身分**：Andy 在自己的電腦上執行 Terraform，並用 `gcloud auth print-access-token` 取得自己帳號的短期 token（約 1 小時過期）。CI 不執行 Terraform，所以 `github-deployer` 不需要管理 IAM 的權限。
- **機密的值**：Terraform 只管機密的「容器」和讀取權限，不管內容。因此機密的值不會出現在 Terraform state（Terraform 記錄資源現況的檔案）裡。
- **手動腳本**：[setup-gcp.sh](../scripts/setup-gcp.sh) 是早期的互動式部署腳本，它的授權內容跟目前的 Terraform 不完全相同，例如它會啟用 IAP。讀者應該以 Terraform 為準。

Terraform 使用的 `_iam_member` 資源是「累加式」的（只管理自己寫的那一條綁定）。有人在主控台手動加上其他授權時，`terraform plan` **不會**發現。這就是第 9 節要另外核對的原因。

## 8. Repo 裡看不到的權限

以下權限存在於 GCP，但 repo 沒有定義，作者也沒有核對：

| 項目 | 為什麼重要 |
| :--- | :--- |
| Andy 的 Google 帳號角色 | 建立專案的人通常會有 `roles/owner`（擁有者，幾乎能做所有事）。這個帳號是整個專案最強的身分，應該開啟兩步驟驗證 |
| Compute Engine 預設服務帳號 | 沒有組織的新專案用 `gcloud builds submit` 建置時，Cloud Build（Google 的建置服務）會使用這個帳號。它可能自動拿到 `roles/editor`（編輯者，可以修改大部分資源）。目前的 CI 不使用 Cloud Build，但是部署紀錄裡的手動流程會用到 |
| Cloud Run 服務代理 | Google 自動授權給它，用來拉取映像檔等工作。所以 `kanban-run` 不需要讀取映像檔倉庫的權限 |
| Terraform state bucket | `kanban-prod-517109-tfstate` 由指令手動建立，建立時已禁止公開存取。Repo 沒有記錄誰能讀寫它 |
| IAP 名單與開關 | `terraform.tfvars` 可以覆寫預設值，而這個檔案不進版控 |

## 9. 自己動手核對線上設定

以下指令都只讀取設定，不會修改任何東西。Andy 可以在已登入 gcloud 的 PowerShell 裡執行。

**專案層級的授權**（應該看到 `kanban-run` 的 `cloudsql.client` 和 `github-deployer` 的 `run.developer`；也請留意有沒有 `roles/editor`）：

```powershell
gcloud projects get-iam-policy kanban-prod-517109 --flatten="bindings[].members" --format="table(bindings.role, bindings.members)"
```

**誰能呼叫網站**（公開模式應該看到 `allUsers`）：

```powershell
gcloud run services get-iam-policy kanban-studio --region=asia-east1 --project=kanban-prod-517109
```

**誰能讀機密**（每個機密應該都只看到 `kanban-run`）：

```powershell
foreach ($s in "kanban-db-conn","gemini-api-key","jwt-signing-key","kanban-initial-password") { $s; gcloud secrets get-iam-policy $s --project=kanban-prod-517109 }
```

**誰能使用兩個服務帳號**：

```powershell
foreach ($a in "kanban-run","github-deployer") { $a; gcloud iam service-accounts get-iam-policy "$a@kanban-prod-517109.iam.gserviceaccount.com" --project=kanban-prod-517109 }
```

**服務帳號有沒有金鑰檔**（兩個帳號都應該沒有結果）：

```powershell
foreach ($a in "kanban-run","github-deployer") { $a; gcloud iam service-accounts keys list --iam-account="$a@kanban-prod-517109.iam.gserviceaccount.com" --managed-by=user --project=kanban-prod-517109 }
```

**誰能推映像檔**：

```powershell
gcloud artifacts repositories get-iam-policy kanban --location=asia-east1 --project=kanban-prod-517109
```

**誰能讀寫 Terraform state**：

```powershell
gcloud storage buckets get-iam-policy gs://kanban-prod-517109-tfstate
```

**WIF 的信任條件**：

```powershell
gcloud iam workload-identity-pools providers describe github-repo --workload-identity-pool=github --location=global --project=kanban-prod-517109 --format="value(attributeCondition)"
```

## 10. 目前配置的評價

**做得好的地方：**

- 網站和部署使用不同的服務帳號，兩者的工作不混在一起。
- 每個機密各自授權，映像檔倉庫和 `kanban-run` 也只在單一資源上授權。
- GitHub 不存放 GCP 金鑰，WIF 也限定了 repo 和分支。

**可以再收緊的地方**（本文只記錄，沒有修改任何權限）：

| 優先順序 | 現況 | 建議 | 修改前要注意 |
| :--- | :--- | :--- | :--- |
| 1 | `main` 的規則集沒有要求 CI 通過 | 依 [CICD_TUTORIAL.md](CICD_TUTORIAL.md) 在規則集加入必要的 status check | 只改文件的 PR 不會觸發 CI，會因此卡住，需要先調整 workflow |
| 2 | WIF 用 repo **名稱**判斷來源 | 改用 `repository_id`（GitHub 給 repo 的固定數字編號，不會被重複使用）。Google 官方也建議這樣做，因為 repo 或帳號被刪除後，別人可能註冊同樣的名稱 | 屬性對應、條件和 `principalSet` 要一起改，否則部署會失敗 |
| 3 | `github-deployer` 的 `run.developer` 涵蓋整個專案 | 改成只授權 `kanban-studio` 這個服務 | 目前專案只定義了一個服務，實際差異不大；修改後要跑一次部署確認 |
| 4 | `kanban-run` 仍可讀 `kanban-initial-password` | 移除這條讀取權限 | 直接從 `secrets.tf` 的清單刪掉名稱，會連機密一起刪除。回滾到仍引用這個機密的舊 revision 也會無法啟動 |

## 11. 常見錯誤怎麼查？

| 症狀 | 優先檢查 |
| :--- | :--- |
| 瀏覽器顯示 `403 Forbidden ... does not have permission to get URL /` | `run.invoker` 有沒有給 `allUsers`（公開模式）；IAP 有沒有真的啟用（IAP 模式） |
| GitHub 的 `auth` 步驟失敗 | Workflow 是否在 `main` 執行；repo 有沒有改名 |
| 部署出現 `iam.serviceaccounts.actAs` 權限錯誤 | `github-deployer` 在 `kanban-run` 上有沒有 `serviceAccountUser` |
| 新 revision 因為讀不到 secret 而無法啟動 | `kanban-run` 在該機密上有沒有 `secretAccessor` |
| 網站連不上 Cloud SQL | 先查 `cloudsql.client`，再查連線字串裡的帳號密碼 |

IAM 修改後不會立刻生效。Google 官方說明通常需要約 2 分鐘，也可能需要 7 分鐘以上。讀者剛改完權限就遇到錯誤時，可以先等幾分鐘再試。

## 延伸閱讀

- 本專案：[DEPLOY_GCP_LOG.md](DEPLOY_GCP_LOG.md)（部署過程）、[CICD_TUTORIAL.md](CICD_TUTORIAL.md)（自動部署）、[Terraform README](../infra/terraform/README.md)
- Google 官方文件：
  - [IAM 總覽](https://docs.cloud.google.com/iam/docs/overview)、[權限生效時間](https://docs.cloud.google.com/iam/docs/access-change-propagation)、[服務帳號類型](https://docs.cloud.google.com/iam/docs/service-account-types)
  - [Cloud Run 角色](https://docs.cloud.google.com/run/docs/reference/iam/roles)、[部署 Cloud Run 所需的角色](https://docs.cloud.google.com/run/docs/deploying)、[Cloud Run 使用機密](https://docs.cloud.google.com/run/docs/configuring/services/secrets)
  - [Artifact Registry 存取控制](https://docs.cloud.google.com/artifact-registry/docs/access-control)、[Secret Manager 存取控制](https://docs.cloud.google.com/secret-manager/docs/access-control)
  - [用 WIF 連接部署流程](https://docs.cloud.google.com/iam/docs/workload-identity-federation-with-deployment-pipelines)、[Cloud Build 預設服務帳號](https://docs.cloud.google.com/build/docs/cloud-build-service-account-updates)、[在 Cloud Run 使用 IAP](https://docs.cloud.google.com/run/docs/securing/identity-aware-proxy-cloud-run)
