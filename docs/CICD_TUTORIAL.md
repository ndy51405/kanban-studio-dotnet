# CI/CD：GitHub Actions → Cloud Run（`CICD_TUTORIAL.md`）

Workflow 檔：[.github/workflows/ci-cd.yml](../.github/workflows/ci-cd.yml)

| 觸發時機 | 執行內容 |
| :--- | :--- |
| 開 PR 到 `main`、PR 有新 commit | 後端測試、前端建置與測試、Docker 映像檔能否建置 |
| PR 合併進 `main`（push 到 `main`） | 後端與前端測試通過後，建置映像檔推到 Artifact Registry，再部署到 Cloud Run |
| Actions 頁面手動執行（`main`） | 同上，用來重新部署 |

```mermaid
flowchart LR
    PR["PR → main"] --> CI["CI<br/>backend / frontend / docker"]
    Merge["合併進 main"] --> CI2["CI<br/>backend / frontend"] --> Build["docker build & push<br/>Artifact Registry"] --> Deploy["gcloud run deploy"]
```

- **只改文件不觸發**：PR 或 push 如果只動到 `docs/**` 或 `*.md`，整個 workflow 不會跑，也不會重新部署（這些檔案不會進映像檔）。要強制部署，就從 Actions 頁面手動執行。如果之後在 ruleset 加了「必要的 status check」，只改文件的 PR 會因為等不到 check 而卡住，到時要改成在 job 裡判斷路徑。
- **不用金鑰檔**：GitHub Actions 透過 Workload Identity Federation（WIF）換取 GCP 短期憑證，GitHub 上不需要存任何 secret。
- **只換映像檔**：部署只指定新的映像檔，secret、Cloud SQL 連線、IAP、擴展設定都沿用上一版。要改這些設定時，照 [DEPLOY_GCP_LOG.md](DEPLOY_GCP_LOG.md) 第 6 段手動部署一次。
- **映像檔標籤**是完整的 commit SHA，Cloud Run 的 revision 可以直接對應到 commit。
- PR 階段**不會**拿到 GCP 憑證：WIF 只接受 `main` 分支的 token。

---

## 一次性設定：GCP

GCP 這邊需要的資源（服務帳號 `github-deployer`、它的權限、Workload Identity Pool 與 Provider）都寫在 [infra/terraform/cicd.tf](../infra/terraform/cicd.tf)，照 [infra/terraform/README.md](../infra/terraform/README.md) 執行 `terraform apply` 就會建立。

- Provider 只接受這個 repo 的 `main` 分支：`assertion.repository == 'ndy51405/kanban-studio-dotnet' && assertion.ref == 'refs/heads/main'`。
- `github-deployer` 只有三個權限：部署 Cloud Run（`roles/run.developer`）、推映像檔到 `kanban` 倉庫（`roles/artifactregistry.writer`）、以 `kanban-run` 身分部署（`roles/iam.serviceAccountUser`）。
- Pool、Provider、服務帳號的名字寫死在 workflow 的 `env` 區塊（`WIF_PROVIDER`、`DEPLOY_SA`），跟 `terraform output` 的 `wif_provider`、`deployer_service_account` 要一致。

> IAM 權限生效可能要等幾分鐘。第一次部署出現 `Permission denied` 時，稍等再按 **Re-run jobs**。

## 一次性設定：GitHub

1. **合併前必須通過 CI**：repo 的 Settings → Rules → Rulesets → New branch ruleset
   - Target branches：`main`
   - 勾選 **Require a pull request before merging**
   - 勾選 **Require status checks to pass**，加入 `Backend tests`、`Frontend build & tests`、`Docker build`（要先讓 workflow 跑過一次才選得到）
2. **（選用）部署前人工核准**：第一次部署後，GitHub 會自動建立 `production` environment。到 Settings → Environments → `production` 加上 Required reviewers，之後每次部署都要按核准才會進行。

## 驗證

1. 開一個 PR 到 `main`，PR 頁面應該出現三個 check，全部綠燈。
2. 合併後到 Actions 頁面，`Deploy to Cloud Run` 應該在測試後執行。
3. 確認新 revision 用的是這次的 commit：

```powershell
gcloud run services describe kanban-studio --region=asia-east1 --project=kanban-prod-517109 --format="value(spec.template.spec.containers[0].image)"
```

## 回滾

GitHub 上 revert 那個 PR 再合併，就會重新部署舊版。急的話直接切流量（見 [DEPLOY_GCP_LOG.md](DEPLOY_GCP_LOG.md)「之後更新網站」）：

```powershell
gcloud run services update-traffic kanban-studio --region=asia-east1 --to-revisions=<revision 名稱>=100
```

## 注意事項

- 每次合併都會推一個映像檔。Artifact Registry 的清除政策（`infra/terraform/registry.tf`）只保留最新 10 個。
- 資料庫結構用 EF Core Migrations 管理，新版啟動時自動套用。改 Entity 後用 `dotnet ef migrations add <名稱> --project backend/src/KanbanStudio.Api --output-dir Data/Migrations` 產生 migration，跟程式一起 commit。
- 後端測試用 Testcontainers 啟動 PostgreSQL，GitHub 的 ubuntu runner 內建 Docker。本機跑測試前要先開 Docker Desktop。
