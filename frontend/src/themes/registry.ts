import type { MessageKey } from "@/i18n";

// Every themes/<id>.css is loaded here, so adding a Theme needs no import elsewhere.
import.meta.glob("./*.css", { eager: true });

export interface ThemeDefinition {
  /** Matches the file name themes/<id>.css and its [data-theme="<id>"] selector. */
  id: string;
  /** The Theme's name in the dictionary, shown in the Theme menu. */
  labelKey: MessageKey;
  /** Three colours for the menu swatch: ground, surface, accent. */
  swatch: readonly [string, string, string];
  colorScheme: "light" | "dark";
}

/**
 * The only list of Themes (docs/adr/0001). Adding a Theme: add themes/<id>.css setting every token in
 * contract.ts, an entry here, and its name in both dictionaries. The tests check all three.
 * Its fonts and pictures sit beside it in themes/fonts/ and themes/assets/.
 */
export const THEMES: readonly ThemeDefinition[] = [
  { id: "default", labelKey: "theme.default", swatch: ["#e9e2cf", "#13294b", "#b58f4f"], colorScheme: "light" },
  { id: "origami", labelKey: "theme.origami", swatch: ["#d6c69f", "#fbf6ea", "#ec7a2c"], colorScheme: "light" },
  { id: "space", labelKey: "theme.space", swatch: ["#08142b", "#2c3d59", "#2fc6b7"], colorScheme: "dark" },
  { id: "forest", labelKey: "theme.forest", swatch: ["#1c3125", "#2c4a35", "#3b2a1d"], colorScheme: "light" },
];

export const DEFAULT_THEME_ID = "default";

/** The Theme used when the system prefers dark and nothing was chosen yet, if it is registered. */
export const DARK_THEME_ID = "space";

export const findTheme = (id: string | null | undefined): ThemeDefinition | undefined =>
  THEMES.find((theme) => theme.id === id);

/** A registered Theme id: the one asked for when it exists, else Default. */
export const resolveThemeId = (id: string | null | undefined): string => findTheme(id)?.id ?? DEFAULT_THEME_ID;
