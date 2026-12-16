import { describe, expect, it } from "vitest";
import { CONTRAST_PAIRS, THEME_TOKENS, type ThemeToken } from "./contract";
import { THEMES } from "./registry";
import { en } from "@/i18n/en";

const sources = import.meta.glob("./*.css", { query: "?raw", import: "default", eager: true }) as Record<string, string>;

/** Every `--token: value;` declared in a block whose selector names [data-theme="<id>"]. */
function tokensOf(id: string): Map<string, string> {
  const css = sources[`./${id}.css`] ?? "";
  const tokens = new Map<string, string>();
  const blocks = css.replace(/\/\*[\s\S]*?\*\//g, "").matchAll(/([^{}]+)\{([^{}]*)\}/g);
  for (const [, selector, body] of blocks) {
    if (!selector.includes(`[data-theme="${id}"]`)) continue;
    for (const [, name, value] of body.matchAll(/--([\w-]+)\s*:\s*([^;]+);/g)) {
      tokens.set(name, value.trim());
    }
  }
  return tokens;
}

type Rgba = [number, number, number, number];

function parseColor(value: string, tokens: Map<string, string>, depth = 0): Rgba {
  const ref = value.match(/^var\(--([\w-]+)\)$/);
  if (ref) {
    const target = tokens.get(ref[1]);
    if (!target || depth > 5) throw new Error(`unresolved ${value}`);
    return parseColor(target, tokens, depth + 1);
  }
  const hex = value.match(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i);
  if (hex) {
    const digits = hex[1].length === 3 ? [...hex[1]].map((d) => d + d).join("") : hex[1];
    return [0, 2, 4].map((i) => parseInt(digits.slice(i, i + 2), 16)).concat(1) as Rgba;
  }
  const rgb = value.match(/^rgba?\(\s*([\d.]+)[\s,]+([\d.]+)[\s,]+([\d.]+)(?:[\s,/]+([\d.]+))?\s*\)$/);
  if (rgb) {
    return [Number(rgb[1]), Number(rgb[2]), Number(rgb[3]), rgb[4] === undefined ? 1 : Number(rgb[4])];
  }
  throw new Error(`cannot read colour ${value}`);
}

/** A see-through colour laid over its ground, as the page shows it. */
const over = ([r, g, b, a]: Rgba, [R, G, B]: Rgba): Rgba => [r * a + R * (1 - a), g * a + G * (1 - a), b * a + B * (1 - a), 1];

const luminance = ([r, g, b]: Rgba) => {
  const channel = (c: number) => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
  };
  return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b);
};

function contrast(id: string, text: ThemeToken, ground: ThemeToken): number {
  const tokens = tokensOf(id);
  const page = over(parseColor(tokens.get("bg")!, tokens), [255, 255, 255, 1]);
  const back = over(parseColor(tokens.get(ground)!, tokens), page);
  const fore = over(parseColor(tokens.get(text)!, tokens), back);
  const [hi, lo] = [luminance(fore), luminance(back)].sort((a, b) => b - a);
  return (hi + 0.05) / (lo + 0.05);
}

/**
 * Pairs that miss AA in today's look, which PR 1 carries over unchanged. PR 2 (the Default redesign,
 * docs/PLAN.md 4.8) brings them to AA and must empty this list.
 */
const LEGACY_BELOW_AA: Record<string, string[]> = {
  default: [
    "ink-muted/panel",
    "ink-muted/card",
    "ink-muted/field",
    "on-column-muted/column",
    "column-action/column",
    "link/card",
  ],
};

describe("theme registry", () => {
  it("has unique ids that the backend accepts", () => {
    const ids = THEMES.map((theme) => theme.id);
    expect(new Set(ids).size).toBe(ids.length);
    for (const id of ids) expect(id).toMatch(/^[a-z][a-z0-9-]{1,31}$/);
  });

  it("starts with Default", () => {
    expect(THEMES[0].id).toBe("default");
  });

  it("has a theme file for each entry and an entry for each theme file", () => {
    const files = Object.keys(sources).map((path) => path.replace(/^\.\/|\.css$/g, ""));
    expect(files.sort()).toEqual(THEMES.map((theme) => theme.id).sort());
  });

  it("names each theme in the dictionary", () => {
    for (const theme of THEMES) expect(en).toHaveProperty(theme.labelKey);
  });
});

describe.each(THEMES.map((theme) => theme.id))("theme %s", (id) => {
  it("sets every token in the contract", () => {
    const tokens = tokensOf(id);
    const missing = THEME_TOKENS.filter((token) => !tokens.has(token));
    expect(missing).toEqual([]);
  });

  it.each(CONTRAST_PAIRS.map(([text, ground]) => [`${text}/${ground}`, text, ground] as const))(
    "%s reaches WCAG AA",
    (pair, text, ground) => {
      const ratio = contrast(id, text, ground);
      if (LEGACY_BELOW_AA[id]?.includes(pair)) {
        expect(ratio).toBeLessThan(4.5); // fails today; drop it from the list once it passes
        return;
      }
      expect(ratio).toBeGreaterThanOrEqual(4.5);
    }
  );
});
