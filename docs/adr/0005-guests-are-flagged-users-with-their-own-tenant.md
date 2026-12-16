# Guest 是有 flag 標記、擁有自己 Tenant 的 User，資料永久保留

「以訪客進入」時（`POST /api/auth/guest`），後端用和註冊相同的方式建立一個 Tenant、一個 User 和一張 Sample Board。差別在於這個 User 的 `IsGuest` 是 true，沒有密碼，名稱是自動產生的 `guest-` 加 8 個隨機字元，撞名時重新產生。JWT 會帶 `guest` claim。看板、AI、Undo 這些多租戶程式碼都不用改，訪客之間也完全隔離。

- 所有「是不是訪客」的判斷都看 `IsGuest`，絕對不看名稱。註冊時允許使用 `guest-` 開頭的名稱。
- 一律拒絕 Guest 用密碼登入。
- Guest 可以升級成 Registered User（`POST /api/auth/upgrade`）：設定使用者名稱和密碼後，同一列 User 直接轉換，看板保留，並重新發 token。
- Guest 的 token 效期和一般使用者一樣是 8 小時，不提供續期。
- 濫用防護：沿用 `auth` 速率限制（每個 IP 每分鐘 10 次）；另外每個 IP 每天最多建立 20 個訪客，用記憶體計數，每個執行個體各自計算。Guest Tenant 的 AI 每日額度是 10 次，全站每天 1000 次的上限不變。

## Considered Options

- **共用一個示範 Tenant**：訪客之間會互相覆蓋看板，AI 額度也會被一個人用光。
- **純前端 localStorage 看板**：沒有 AI 功能，而且要維護第二套存取邏輯。
- **到期自動清除（24 小時）**：資料量很小，所以選擇不清除，也不需要清理排程。
- **30 天滑動效期的 token，或復原碼**：為了簡單沒有採用。

## Consequences

Guest 的 token 過期、登出或清除瀏覽器資料後，看板仍然留在資料庫裡，但沒有人能再打開，成為孤兒資料。這是我們刻意接受的結果。所以 Guest 登出前一定要跳確認，並建議先儲存為正式帳號。日後如果孤兒資料變多，可以用「`IsGuest` 為 true 且長期沒有活動」作為條件清理。
