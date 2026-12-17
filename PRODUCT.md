# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Primarily people evaluating Andy's work: interviewers, recruiters and friends who open the live site, often for the first time and often as a **Guest**, to try the board and the AI assistant within a few minutes. Desktop and phone matter equally: a link is as likely to be opened from a chat app on a phone as on a laptop.

## Product Purpose

A personal kanban board with an AI project assistant that edits the board from natural-language requests. It exists as a portfolio piece that has to work for real: success is a first-time visitor reaching a working board in one click, moving cards, asking the AI to change the board, and leaving with a clear impression of the craft behind it.

## Positioning

The AI assistant changes the board itself (add, move, edit, delete cards, rename columns) through structured output, with undo, per-tenant isolation and daily AI quotas, rather than only chatting beside it.

## Operating Context

- Two screens: sign-in (sign in, register, continue as **Guest**) and the board (five columns, drag and drop, card editing, reset to the **Sample Board**, AI chat sidebar with today's AI quota and undo).
- A sticky top navigation bar on both screens: brand "Andy's Side Project", **Locale** switch (中 / EN), **Theme** menu, and once signed in a user menu whose button shows the username (or "Guest"); for **Guests** that menu also holds "save as account".
- Interface in Traditional Chinese (`zh-TW`) and English (`en`); server error messages stay in English.

## Capabilities and Constraints

- Four **Themes**: Default, Origami, Space and Forest. Themes change appearance only, never layout, components or behaviour.
- A Theme is one CSS file of semantic tokens and decoration plus one registry entry; adding another must stay that cheap (see docs/adr/0001).
- First visit with no saved Theme: Space if the system prefers dark, otherwise Default.
- Stack: React 19, TypeScript, Tailwind CSS 4 (frontend); ASP.NET Core 10, PostgreSQL, Gemini (backend); Cloud Run.

## Brand Commitments

- Name shown in the interface: "Andy's Side Project"; board heading "AI-Powered Kanban".
- Theme colours pinned by the owner: Default, light khaki and deep navy (replaces the old navy/purple/yellow look); Origami, khaki and warm orange; Space, navy and teal with blue-grey cards set apart from the night ground; Forest, layered greens and browns.

## Evidence on Hand

- The real Sample Board content (`backend/src/KanbanStudio.Api/Data/BoardSeed.cs`), in English; a Traditional Chinese version is planned.
- No testimonials, metrics or logos exist; none are to be invented.

## Product Principles

1. A first-time visitor reaches a working board in one click.
2. The board is the work; chrome and theme decoration never compete with the cards.
3. Every theme is a complete, equally cared-for experience, not a recolour.
4. The AI's changes are always visible and reversible.

## Accessibility & Inclusion

- WCAG 2.1 AA text contrast in every Theme.
- `prefers-reduced-motion` turns off decorative motion in every Theme.
- Fonts are self-hosted; no external font services.
