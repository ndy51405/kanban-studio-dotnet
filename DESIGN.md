---
name: Andy's Kanban Studio
description: One kanban board with an AI assistant, made in four materials.
colors:
  default-khaki-stock: "#e9e2cf"
  default-warm-sheet: "#f7f3e9"
  default-column-stock: "#f1ebdc"
  default-card-white: "#fffdf8"
  default-field: "#f3eee2"
  default-navy-ink: "#13294b"
  default-slate-muted: "#4a576d"
  default-chart-blue: "#275797"
  default-brass: "#b58f4f"
  origami-kraft: "#d6c69f"
  origami-nav-kraft: "#e6d8b6"
  origami-folded-sheet: "#efe5cc"
  origami-column-sheet: "#e9ddc0"
  origami-writing-paper: "#fbf6ea"
  origami-field: "#f5eddb"
  origami-olive-ink: "#2f2618"
  origami-olive-muted: "#66543a"
  origami-ember: "#b54a14"
  origami-ember-link: "#a3420f"
  origami-fold-orange: "#ec7a2c"
  space-night: "#08142b"
  space-plate: "#0f2142"
  space-column: "#0f2141"
  space-blue-grey-card: "#2c3d59"
  space-field: "#0b1a35"
  space-starlight: "#eef3f9"
  space-mist: "#b9c6d7"
  space-column-mist: "#a3b6cf"
  space-teal: "#2fc6b7"
  space-teal-link: "#6fe0d3"
  space-deep-navy-ink: "#04132a"
  forest-pine-floor: "#1c3125"
  forest-bark-nav: "#3b2a1d"
  forest-moss-column: "#2c4a35"
  forest-lichen: "#ecefdf"
  forest-birch-card: "#f7f4e8"
  forest-field: "#e6e7d4"
  forest-bark-ink: "#33241a"
  forest-bark-muted: "#5c4733"
  forest-pale-moss: "#eef3e6"
  forest-sage-muted: "#bccfb7"
  forest-fern-light: "#cfe5a8"
  forest-green: "#2e683d"
  forest-fern: "#86b45e"
typography:
  display:
    fontFamily: "Manrope, -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "36px"
    fontWeight: 650
    lineHeight: 1.15
    letterSpacing: "-0.015em"
  display-origami:
    fontFamily: "'Bricolage Grotesque', -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "36px"
    fontWeight: 650
    lineHeight: 1.15
    letterSpacing: "-0.015em"
  display-space:
    fontFamily: "Sora, -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "36px"
    fontWeight: 650
    lineHeight: 1.15
    letterSpacing: "-0.015em"
  display-forest:
    fontFamily: "'Alegreya Sans', -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "36px"
    fontWeight: 650
    lineHeight: 1.15
    letterSpacing: "-0.015em"
  headline:
    fontFamily: "Manrope, -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "30px"
    fontWeight: 650
    lineHeight: 1.2
    letterSpacing: "-0.01em"
  title:
    fontFamily: "Manrope, -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "18px"
    fontWeight: 650
    lineHeight: 1.35
  card-title:
    fontFamily: "Manrope, -apple-system, 'Segoe UI', 'PingFang TC', 'Microsoft JhengHei', sans-serif"
    fontSize: "15px"
    fontWeight: 650
    lineHeight: 1.35
  body:
    fontFamily: "-apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, 'PingFang TC', 'Microsoft JhengHei', 'Noto Sans TC', sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: 1.6
  label:
    fontFamily: "-apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, 'PingFang TC', 'Microsoft JhengHei', 'Noto Sans TC', sans-serif"
    fontSize: "12px"
    fontWeight: 600
    lineHeight: 1.5
    letterSpacing: "0.2em"
rounded:
  small: "8px"
  control: "10px"
  card: "12px"
  column: "16px"
  panel: "20px"
spacing:
  xs: "8px"
  sm: "12px"
  md: "16px"
  lg: "24px"
  xl: "40px"
components:
  button-primary:
    backgroundColor: "{colors.default-navy-ink}"
    textColor: "{colors.default-card-white}"
    rounded: "{rounded.control}"
    padding: "14px 24px"
    typography: "{typography.body}"
  button-secondary:
    backgroundColor: "{colors.default-card-white}"
    textColor: "{colors.default-navy-ink}"
    rounded: "{rounded.control}"
    padding: "16px 20px"
    typography: "{typography.label}"
  input:
    backgroundColor: "{colors.default-field}"
    textColor: "{colors.default-navy-ink}"
    rounded: "{rounded.control}"
    padding: "12px 16px"
  nav:
    backgroundColor: "{colors.default-warm-sheet}"
    textColor: "{colors.default-navy-ink}"
    height: "64px"
    padding: "0 24px"
  nav-button:
    backgroundColor: "{colors.default-card-white}"
    textColor: "{colors.default-navy-ink}"
    rounded: "{rounded.small}"
    height: "38px"
    padding: "0 12px"
  column:
    backgroundColor: "{colors.default-column-stock}"
    textColor: "{colors.default-navy-ink}"
    rounded: "{rounded.column}"
    padding: "16px"
  card:
    backgroundColor: "{colors.default-card-white}"
    textColor: "{colors.default-navy-ink}"
    rounded: "{rounded.card}"
    padding: "16px"
  header-panel:
    backgroundColor: "{colors.default-warm-sheet}"
    textColor: "{colors.default-navy-ink}"
    rounded: "{rounded.panel}"
    padding: "32px"
---

# Design System: Andy's Kanban Studio

The source of truth for values is the theme files: `docs/design/themes/<id>.css` today, `frontend/src/themes/<id>.css` once PR 1 lands. The frontmatter records the Default theme's tokens and every theme's palette; the prose explains how the four themes differ.

## Overview

**Creative North Star: "The Same Board, Four Materials"**

The board never changes. Five columns, a header panel, a sticky navigation bar and an AI sidebar sit in the same place, at the same size, in every theme. What changes is the material the board is made of: Default is drafting stock with navy ink, Origami is folded kraft paper, Space is a night-sky chart, and Forest is a layered woodland. A theme is a material, not a recolour. Each theme commits to its own grounds, surfaces, markers, corner language, display face and one piece of decoration, and changes nothing else.

The work is an Operate surface. Visitors come to move cards and talk to the AI, often as first-time guests evaluating the portfolio, on a phone as often as a laptop. Every material therefore stays quiet behind the cards. Texture lives on the ground and the panels, never under text. Decoration stays at the page edges behind solid surfaces, and motion conveys state, except for one slow star twinkle that stops under reduced motion.

We refuse the recoloured SaaS dashboard: gradient colour blobs floating behind content, glowing coloured shadows on dark grounds, gradient text, and tiny tracked labels stacked over headings.

**Key Characteristics:**
- One layout and one component set; four complete materials expressed through semantic tokens and theme decoration.
- Every text and ground pair meets WCAG AA (4.5:1) in every theme, checked by script.
- Self-hosted display faces, one per theme; system sans with Traditional Chinese fallbacks for body text.
- Decoration is authored artwork (SVG) or CSS texture at the page edges, never a coloured haze.

## Colors

Each theme owns a full palette; components read semantic roles (`--ink`, `--card`, `--accent`, `--on-column`…), never theme colours.

### Primary
- **Navy Ink** (#13294b): Default's text, primary buttons and avatar. 14.3:1 on Card White.
- **Ember** (#b54a14): Origami's primary buttons; Ember Link (#a3420f) is its link colour.
- **Night Teal** (#2fc6b7): Space's primary buttons, always with Deep Navy Ink (#04132a) text (8.7:1); Teal Link (#6fe0d3) for links.
- **Forest Green** (#2e683d): Forest's primary buttons, with Birch Card (#f7f4e8) text (6.0:1), and its links.

### Secondary
- **Chart Blue** (#275797): Default's links, focus ring and column "add card" action.
- **Brass** (#b58f4f), **Fold Orange** (#ec7a2c), **Fern** (#86b45e), Night Teal: each theme's marker colour, used only for decoration (column markers, brand mark, dots). Never text.

### Neutral
- **Default:** Khaki Stock ground (#e9e2cf), Warm Sheet panels and nav (#f7f3e9), Column Stock (#f1ebdc), Card White (#fffdf8), Slate Muted secondary text (#4a576d).
- **Origami:** Kraft ground (#d6c69f), Folded Sheet panels (#efe5cc), Column Sheet (#e9ddc0), Writing Paper cards (#fbf6ea), Olive Ink (#2f2618) and Olive Muted (#66543a).
- **Space:** Night ground (#08142b), Plate panels (#0f2142), columns (#0f2141), Blue-Grey Cards (#2c3d59), Starlight text (#eef3f9), Mist secondary (#b9c6d7) on cards and Column Mist (#a3b6cf) on columns.
- **Forest:** Pine Floor ground (#1c3125), Bark nav (#3b2a1d) with Pale Moss text (#f3ecdc), Moss columns (#2c4a35) with Pale Moss (#eef3e6) and Sage (#bccfb7) text, Lichen panels (#ecefdf), Birch cards (#f7f4e8), Bark Ink (#33241a) and Bark Muted (#5c4733).

### Named Rules
**The Surface Owns Its Ink Rule.** Text on a column uses `--on-column`, text on the nav uses `--on-nav`, everything else uses `--ink`. That is what lets Forest put light cards on dark moss columns; a component that hard-codes `--ink` on a column breaks Forest.

**The Marker Is Never Text Rule.** Marker colours (Brass, Fold Orange, Fern, Night Teal as marker) only fill shapes. They never carry a word, so they are exempt from contrast and free to be bright.

**The Blue-Grey Card Rule.** In Space the card is lighter than everything around it (#2c3d59 on #0f2141), so cards read as objects floating over the night, not holes in it.

## Typography

**Display Fonts:** Manrope (Default), Bricolage Grotesque (Origami), Sora (Space), Alegreya Sans (Forest); each falls back to the body stack, so Chinese headings use the system CJK face.
**Body Font:** System sans (`-apple-system, 'Segoe UI', Roboto, … 'PingFang TC', 'Microsoft JhengHei', 'Noto Sans TC'`) in every theme. The display face is the theme's voice; the body stays a workhorse.

### Hierarchy
- **Display** (650, 36px, 1.15, -0.015em): board header title only; 28px under 720px.
- **Headline** (650, 30px, 1.2): sign-in card title.
- **Title** (650, 18–20px, 1.35): column titles and the AI sidebar title.
- **Card Title** (650, 15px, 1.35): card headings.
- **Body** (400, 14px, 1.6): card details, descriptions, chat messages; description measure capped at 36rem.
- **Label** (600, 12px, 0.2em tracking, uppercase in Latin): card counts and secondary buttons. Nothing functional goes below 11px.

### Named Rules
**The One Voice Per Theme Rule.** Only the display role changes face between themes. Body, labels and controls stay on the system sans, so switching theme never reflows a form.

## Layout

Board content sits in a centred container (max 1500px) with 24px side padding and 40px between the header panel and the columns; under 720px, 14px sides and 24px gaps. Columns are a five-up grid with 24px gutters; under 1100px they flow as `auto-fill, minmax(240px, 1fr)`, and on phones they stack. Cards stack with 12px gaps inside 16px column padding. The sign-in card is centred (max 440px) in the viewport below the nav. The sticky nav is 64px tall; the AI sidebar is a 420px right-hand sheet that starts below the nav, full width on phones.

Spacing steps: 8, 12, 16, 24, 40px.

## Elevation & Depth

Depth is ambient and soft, tinted from each theme's ink (navy, olive-brown, black, pine), never coloured glow.

**Shadow Vocabulary** (Default values; each theme retints them):
- **panel** (`0 1px 2px rgba(19,41,75,.06), 0 14px 30px -18px rgba(19,41,75,.35)`): header panel, columns, sign-in card.
- **card** (`0 1px 2px rgba(19,41,75,.08), 0 6px 14px -10px rgba(19,41,75,.35)`): cards at rest.
- **card-hover** (`0 2px 4px rgba(19,41,75,.08), 0 14px 24px -12px rgba(19,41,75,.45)`): card hover, with a 2px lift.
- **pop** (`0 2px 6px rgba(19,41,75,.10), 0 20px 36px -14px rgba(19,41,75,.45)`): menus and the mobile settings sheet.

### Named Rules
**The No Glow Rule.** No zero-offset coloured halos and no coloured blurred shadows on dark grounds. Space shadows are black; Origami shadows are a short paper lift with a 1px top highlight.

## Shapes

Each theme owns its corner language through five radius tokens (small, control, card, column, panel):
- **Default:** 8 / 10 / 12 / 16 / 20px, gently drafted corners with navy hairline borders on panels.
- **Origami:** 4 / 4 / 2 / 4 / 6px, crisp paper edges; cards carry a folded corner; each panel and column one diagonal crease.
- **Space:** 10 / 12 / 14 / 20 / 24px, smooth instrument plates.
- **Forest:** 8 / 10 / 12 / 14 / 18px; cards are leaf-shaped (14px 4px 14px 4px).

Markers are each theme's signature form: a brass-and-navy index tab (Default), a folded orange tab and triangles (Origami), an orbit ring with a moon (Space), two fern leaves (Forest).

## Components

### Navigation Bar
Sticky, 64px, full width. Brand mark and "Andy's Kanban Studio" on the left (the possessive drops under 480px). Right: Locale segmented control (中 / EN), Theme menu button (swatch + name + chevron), then the user menu button (avatar + username, or "訪客" for a Guest). Under 720px the Locale and Theme controls fold into one settings button that opens a sheet below the bar. Guests get no extra badge or button: "save as account" lives only in the user menu.

### Buttons
- **Primary:** full-width accent fill with accent ink, 14px/24px padding, control radius; hover brightens slightly, active presses 1px in Origami.
- **Secondary:** card fill, 1px line border, uppercase tracked label, 16px/20px padding; hover moves to the field colour.
- **Guest button:** full-width outlined row with an icon tile, two-line label and an arrow; hover borders in the link colour.

### Inputs
Field fill, 1px line border, control radius, 12px/16px padding. Focus switches the border to the link colour with a 3px link-tinted ring. Placeholders use muted ink at full opacity.

### Columns
Column surface with its own border, panel shadow and 16px padding; marker and card count on top, an editable title (bare input), then cards and a dashed "add card" button in `--column-action`.

### Cards
Card surface, 16px padding, card radius, card shadow. Edit and delete icon buttons appear on hover or keyboard focus at the top-right on a card-coloured backing. Hover lifts 2px (and tilts -0.4° in Origami).

### Menus
Card surface, strong line border, small radius, pop shadow, 6px inset. Items are 9px/10px rows; the theme menu shows a three-colour swatch per theme and a check on the current one; destructive items use the danger ink.

### AI Sidebar
Right-hand sheet below the nav: title row with a close button, a quota strip on the field colour with tabular numbers, message bubbles (user in the accent, AI on the card or field colour) with an "undo" footer after a board change, and an input row with a send button.

## Do's and Don'ts

### Do:
- **Do** put a new theme in one file, `themes/<id>.css`, setting every token in the contract at the top of `docs/design/mock.css`, plus one registry entry.
- **Do** run the contrast check for every theme: ink and ink-muted on panel, card and field; on-nav on nav; on-column and on-column-muted on column; accent-ink on accent; link on card. All at 4.5:1 or above.
- **Do** keep decoration at the page edges in `.deco-a` / `.deco-b` / `.deco::after`, as SVG files in `themes/assets/`, behind opaque surfaces.
- **Do** self-host each theme's display face and load it from the theme file.
- **Do** stop all decorative motion under `prefers-reduced-motion`.

### Don't:
- **Don't** write a colour into a component; read a semantic token.
- **Don't** change layout, spacing or markup per theme; only tokens and decoration differ.
- **Don't** use radial colour blobs, coloured glow shadows, gradient text or glass as decoration.
- **Don't** put a small tracked label above a heading.
- **Don't** use a marker colour for text.
- **Don't** add guest-only chrome to the nav bar; guest actions live in the user menu.
