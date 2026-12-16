---
version: 1
slug: "docs-design-origami-board-html"
primary_target: "docs/design/origami-board.html"
related_targets: ["docs/design/default-login.html","docs/design/default-board.html","docs/design/origami-login.html","docs/design/space-login.html","docs/design/space-board.html","docs/design/forest-login.html","docs/design/forest-board.html"]
---

# Theme mockups: Default, Origami, Space, Forest

Scope: static review mockups of the sign-in screen and the board screen in four Themes (Default redesign, Origami, Space, Forest), with the new sticky navigation bar, Locale switch and Theme menu. A Theme is one CSS file plus one registry entry; adding one must stay that cheap. Mode: Operate. Build path: code-led (app screens).

Audience and job: portfolio visitors reaching a working board in one click (often as Guest); owner reviews the mockups before PR 1-3.

Constraints: same layout and component structure as the Default theme; Themes differ only through semantic tokens plus theme decoration CSS (docs/adr/0001). WCAG AA text contrast, reduced motion honoured, self-hosted fonts. Copy in zh-TW with an EN switch.

Open decisions: none.

## Direction contract

THESIS: A theme is a material the same board is made of, not a colour swap. Origami is the board folded from kraft paper; Space is the board as a star chart. Default is a calm drafting desk; Forest is the board as a layered woodland. Refuses the category default of a recoloured SaaS dashboard with gradient blobs.

OWN-WORLD: Origami: khaki kraft ground with fibre grain, lighter folded sheets for panels and cards, dog-eared card corners, crease shading across panels, small crisp radii, warm-orange folded-triangle markers, ink a deep olive-brown, display face Bricolage Grotesque. Space: deep navy ground with a static star field, panels as night-sky plates with hairline teal borders, orbit-ring markers, teal primary actions with navy text, blue-grey cards set apart from the night ground, rounded radii, display face Sora, no glow halos. Default: light khaki stock with a drafting dot grid, warm-white sheets framed by navy hairlines, deep-navy ink and buttons, brass-and-navy index-tab markers, display face Manrope. Forest: pine floor, moss columns, lichen panels, birch-bark leaf-shaped cards, bark-brown nav and ink, fern-leaf markers, layered tree line, display face Alegreya Sans.

STORY: Visitor lands on sign-in, sees the theme immediately, continues as Guest in one click, sees the five-column board in the same material, can switch Theme and Locale from the navbar at any time, signs out from the user menu.

FIRST VIEWPORT: Sticky 64px navbar (brand left; Locale toggle, Theme menu, user menu or Guest badge right). Sign-in: centred sheet card with title, two fields, primary sign-in, divider, full-width Guest button, register link; the theme's illustration (paper crane, orbits, tree line, or none for Default) at the corners. Board: header panel with title, description, AI assistant and reset buttons; five columns below.

FORM: Existing Default layout, recomposed per theme only through tokens and decoration. seed: none (pinned) "使用impeccable製作一個新主題UI，一個摺紙風格、使用卡其色和暖橘色為主題色" / "一個太空風格、使用藏青色和藍綠色為主題色" / "版面與元件結構與現有預設主題相同" / "預設主題使用impeccable重新設計，以淺卡其色和深藍色為主題色" / "新增一個森林系主題，使用多層次綠色和咖啡色".

FINISH: "unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance"
