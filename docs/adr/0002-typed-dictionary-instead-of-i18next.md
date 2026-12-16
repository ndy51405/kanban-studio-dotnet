# 多語系用自寫的型別字典，不用 i18next

PLAN.md 4.6 原本寫的是 i18next。但這個 App 只有 `zh-TW` 和 `en` 兩種 Locale，字串也只有幾十條，所以改用自己寫的型別字典：每個 Locale 一個物件，加上 `t()` 和 React context。這樣不需要新增套件，key 打錯時 TypeScript 會直接報錯。之後如果語言變多，或需要複數規則、延遲載入，再換成 i18next。

第一次進站時看 `navigator.language`：開頭是 `zh` 就用 `zh-TW`，其他一律用 `en`。

## Consequences

- 後端回傳的錯誤訊息（`detail`）維持英文原樣顯示，不翻譯，也不改成錯誤代碼。前端自己產生的文字一律翻譯。
- 聊天請求會帶上目前的 Locale，讓 AI 用同一種語言回覆。
