/**
 * The Theme contract (docs/adr/0001). Every theme file, themes/<id>.css, sets each of these custom properties on
 * [data-theme="<id>"]. Components read only these tokens, never a colour.
 */
export const THEME_TOKENS = [
  // type
  "font-body",
  "font-display",
  // ground and navigation bar
  "bg",
  "nav",
  "on-nav",
  // text and rules on panels, cards and fields
  "ink",
  "ink-muted",
  "line",
  "line-strong",
  // surfaces
  "panel",
  "card",
  "field",
  // columns carry their own text colours, so a theme can put light cards on dark columns
  "column",
  "on-column",
  "on-column-muted",
  "column-line",
  "column-action",
  // actions
  "accent",
  "accent-ink",
  "link",
  "marker",
  "focus",
  // status
  "danger-bg",
  "danger-line",
  "danger-ink",
  // depth
  "shadow-panel",
  "shadow-card",
  "shadow-card-hover",
  "shadow-pop",
  // shape
  "radius-panel",
  "radius-column",
  "radius-card",
  "radius-control",
  "radius-small",
] as const;

export type ThemeToken = (typeof THEME_TOKENS)[number];

/** Text / ground pairs that must reach WCAG AA (4.5:1) in every theme. */
export const CONTRAST_PAIRS: ReadonlyArray<readonly [text: ThemeToken, ground: ThemeToken]> = [
  ["ink", "panel"],
  ["ink-muted", "panel"],
  ["ink", "card"],
  ["ink-muted", "card"],
  ["ink", "field"],
  ["ink-muted", "field"],
  ["on-nav", "nav"],
  ["on-column", "column"],
  ["on-column-muted", "column"],
  ["column-action", "column"],
  ["accent-ink", "accent"],
  ["link", "card"],
  ["danger-ink", "danger-bg"],
];
