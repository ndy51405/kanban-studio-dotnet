// Mockup behaviour only: theme menu, Locale switch, menus, chat panel and the sample board.
// Not production code; PR 1 rebuilds this in React.
(() => {
  const root = document.documentElement;
  const params = new URLSearchParams(location.search);

  // ---------- Strings (zh-TW is written in the HTML, English lives here) ----------
  const EN = {
    "nav.locale": "Language",
    "nav.theme": "Theme",
    "nav.prefs": "Display settings",
    "user.signedIn": "Signed in as",
    "user.signOut": "Sign out",
    "user.guest": "Guest",
    "user.guestHint": "This board lives only in this browser until you save it as an account.",
    "user.save": "Save as account",
    "login.title": "Sign in",
    "login.lede": "Enter your username and password to open your board.",
    "login.username": "Username",
    "login.password": "Password",
    "login.submit": "Sign in",
    "login.or": "or",
    "login.guest": "Try it as a guest",
    "login.guestSub": "No sign-up. You get your own sample board right away.",
    "login.new": "New here?",
    "login.create": "Create an account",
    "board.eyebrow": "Single board kanban",
    "board.title": "Kanban Studio",
    "board.desc": "Keep momentum visible. Rename columns, drag cards between stages, and capture quick notes without getting buried in settings.",
    "board.ai": "AI assistant",
    "board.reset": "Reset to sample",
    "board.addCard": "Add a card",
    "board.cards": "cards",
    "card.edit": "Edit",
    "card.delete": "Delete",
    "chat.eyebrow": "AI assistant",
    "chat.title": "AI assistant",
    "chat.close": "Close",
    "chat.quota": "AI requests today",
    "chat.u1": "Move “Design card layout” to Review",
    "chat.a1": "Done. “Design card layout” is now in Review, under “QA micro-interactions”.",
    "chat.changed": "Board updated",
    "chat.undo": "Undo",
    "chat.placeholder": "Ask the AI to change the board, or ask a question…",
    "chat.send": "Send",
    "chat.hint": "Press Enter to send",
  };

  // ---------- Theme registry: the only list of themes. Adding a theme = one entry here + themes/<id>.css ----------
  const THEMES = [
    { id: "default", zh: "預設", en: "Default", swatch: ["#e9e2cf", "#13294b", "#b58f4f"] },
    { id: "origami", zh: "摺紙", en: "Origami", swatch: ["#d6c69f", "#fbf6ea", "#ec7a2c"] },
    { id: "space", zh: "太空", en: "Space", swatch: ["#08142b", "#2c3d59", "#2fc6b7"] },
    { id: "forest", zh: "森林", en: "Forest", swatch: ["#1c3125", "#2c4a35", "#3b2a1d"] },
  ];
  for (const t of THEMES) {
    EN[`theme.${t.id}`] = t.en;
    const link = document.createElement("link");
    link.rel = "stylesheet";
    link.href = `themes/${t.id}.css`;
    document.head.append(link);
  }
  const swatchHtml = (colors) => colors.map((c) => `<i style="background:${c}"></i>`).join("");
  const optionsEl = document.querySelector("[data-theme-options]");
  if (optionsEl) {
    optionsEl.innerHTML = THEMES.map((t) => `
      <button type="button" class="menu-item" role="menuitemradio" data-theme-option="${t.id}">
        <span class="swatch">${swatchHtml(t.swatch)}</span><span data-i18n="theme.${t.id}">${t.zh}</span>
        <svg class="icon check" viewBox="0 0 24 24"><path d="M20 6 9 17l-5-5"/></svg>
      </button>`).join("");
  }

  let locale = params.get("lang") === "en" ? "en" : "zh-TW";
  const zh = new Map();
  const textNodes = () => document.querySelectorAll("[data-i18n]");
  textNodes().forEach((el) => zh.set(el, el.textContent));
  const phNodes = () => document.querySelectorAll("[data-i18n-ph]");
  phNodes().forEach((el) => zh.set(el, el.getAttribute("placeholder")));
  const labelNodes = () => document.querySelectorAll("[data-i18n-label]");
  labelNodes().forEach((el) => zh.set(el, el.getAttribute("aria-label")));

  function applyLocale() {
    root.lang = locale;
    const en = locale === "en";
    textNodes().forEach((el) => { el.textContent = en ? EN[el.dataset.i18n] ?? zh.get(el) : zh.get(el); });
    phNodes().forEach((el) => el.setAttribute("placeholder", en ? EN[el.dataset.i18nPh] : zh.get(el)));
    labelNodes().forEach((el) => el.setAttribute("aria-label", en ? EN[el.dataset.i18nLabel] : zh.get(el)));
    document.querySelectorAll("[data-locale]").forEach((b) => b.setAttribute("aria-pressed", String(b.dataset.locale === locale)));
    renderCounts();
  }

  // ---------- Theme ----------
  function applyTheme(id) {
    const theme = THEMES.find((t) => t.id === id) ?? THEMES[0];
    root.dataset.theme = theme.id;
    document.querySelectorAll("[data-theme-option]").forEach((b) => b.setAttribute("aria-checked", String(b.dataset.themeOption === theme.id)));
    const label = document.querySelector("[data-current-theme]");
    if (label) {
      label.dataset.i18n = `theme.${theme.id}`;
      zh.set(label, theme.zh);
      label.textContent = locale === "en" ? theme.en : theme.zh;
    }
    const sw = document.querySelector("[data-current-swatch]");
    if (sw) sw.innerHTML = swatchHtml(theme.swatch);
  }

  // ---------- Menus ----------
  function closeMenus(except) {
    document.querySelectorAll("[data-menu]").forEach((m) => {
      if (except && (m === except || m.contains(except))) return;
      m.dataset.open = "false";
      document.querySelector(`[aria-controls="${m.id}"]`)?.setAttribute("aria-expanded", "false");
    });
  }
  document.addEventListener("click", (e) => {
    const trigger = e.target.closest("[aria-controls]");
    if (trigger) {
      const menu = document.getElementById(trigger.getAttribute("aria-controls"));
      const open = menu.dataset.open !== "true";
      closeMenus(menu);
      menu.dataset.open = String(open);
      trigger.setAttribute("aria-expanded", String(open));
      e.stopPropagation();
      return;
    }
    const themeBtn = e.target.closest("[data-theme-option]");
    if (themeBtn) { applyTheme(themeBtn.dataset.themeOption); closeMenus(); return; }
    const locBtn = e.target.closest("[data-locale]");
    if (locBtn) { locale = locBtn.dataset.locale; applyLocale(); return; }
    if (!e.target.closest("[data-menu]")) closeMenus();
  });
  document.addEventListener("keydown", (e) => { if (e.key === "Escape") { closeMenus(); setChat(false); } });

  // ---------- Chat panel ----------
  const chat = document.querySelector(".chat");
  function setChat(open) {
    if (!chat) return;
    chat.dataset.open = String(open);
    document.querySelector("[data-chat-toggle]")?.setAttribute("aria-expanded", String(open));
  }
  document.querySelector("[data-chat-toggle]")?.addEventListener("click", () => setChat(chat.dataset.open !== "true"));
  document.querySelector("[data-chat-close]")?.addEventListener("click", () => setChat(false));

  // ---------- Sample board (created in the Locale in use when the page opened) ----------
  const SAMPLE = {
    "zh-TW": [
      ["待辦", [["對齊路線圖主題", "擬定季度主題，附上影響說明與衡量指標。"], ["蒐集客戶回饋", "檢視客服標籤、業務筆記與流失原因。"]]],
      ["探索", [["製作分析頁原型", "草擬儀表板版面與主要的下鑽路徑。"]]],
      ["進行中", [["統一狀態用語", "統一整個看板的欄位名稱與語氣。"], ["設計卡片版面", "加強層次與間距，方便快速瀏覽大量卡片。"]]],
      ["審查", [["檢查微互動", "確認 hover、focus 與載入中的狀態。"]]],
      ["完成", [["上線行銷頁", "文案已定稿，素材包已交付。"], ["結束新手引導衝刺", "撰寫版本說明並在內部分享。"]]],
    ],
    en: [
      ["Backlog", [["Align roadmap themes", "Draft quarterly themes with impact statements and metrics."], ["Gather customer signals", "Review support tags, sales notes, and churn feedback."]]],
      ["Discovery", [["Prototype analytics view", "Sketch initial dashboard layout and key drill-downs."]]],
      ["In Progress", [["Refine status language", "Standardize column labels and tone across the board."], ["Design card layout", "Add hierarchy and spacing for scanning dense lists."]]],
      ["Review", [["QA micro-interactions", "Verify hover, focus, and loading states."]]],
      ["Done", [["Ship marketing page", "Final copy approved and asset pack delivered."], ["Close onboarding sprint", "Document release notes and share internally."]]],
    ],
  };
  const ICON_EDIT = '<svg class="icon" viewBox="0 0 24 24"><path d="M17 3a2.85 2.83 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5Z"/><path d="m15 5 4 4"/></svg>';
  const ICON_DEL = '<svg class="icon" viewBox="0 0 24 24"><path d="M3 6h18"/><path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6"/><path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2"/></svg>';
  const ICON_PLUS = '<svg class="icon" viewBox="0 0 24 24"><path d="M12 5v14M5 12h14"/></svg>';
  const esc = (s) => s.replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

  const columnsEl = document.querySelector("[data-columns]");
  if (columnsEl) {
    columnsEl.innerHTML = SAMPLE[locale].map(([title, cards]) => `
      <section class="column">
        <div class="col-top"><span class="col-marker"></span><span class="col-count" data-count="${cards.length}"></span></div>
        <input class="col-title" value="${esc(title)}" aria-label="欄位名稱" data-i18n-label="board.columnTitle">
        <div class="cards">${cards.map(([t, d]) => `
          <article class="card" tabindex="0">
            <h4>${esc(t)}</h4><p>${esc(d)}</p>
            <div class="card-actions">
              <button type="button" aria-label="編輯 ${esc(t)}" title="編輯">${ICON_EDIT}</button>
              <button type="button" aria-label="刪除 ${esc(t)}" title="刪除">${ICON_DEL}</button>
            </div>
          </article>`).join("")}
        </div>
        <button type="button" class="add-card">${ICON_PLUS}<span data-i18n="board.addCard">新增卡片</span></button>
      </section>`).join("");
    EN["board.columnTitle"] = "Column title";
    columnsEl.querySelectorAll("[data-i18n]").forEach((el) => zh.set(el, el.textContent));
    columnsEl.querySelectorAll("[data-i18n-label]").forEach((el) => zh.set(el, el.getAttribute("aria-label")));
  }
  function renderCounts() {
    document.querySelectorAll("[data-count]").forEach((el) => {
      const n = el.dataset.count;
      el.textContent = locale === "en" ? `${n} ${EN["board.cards"]}` : `${n} 張卡片`;
    });
  }

  // Theme from ?theme=, else the file's own data-theme.
  const t = params.get("theme");
  applyTheme(t || root.dataset.theme);
  applyLocale();
  if (location.hash === "#chat") setChat(true);
})();
