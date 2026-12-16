import { detectLocale, isLocale, type Locale } from "@/i18n";
import { DARK_THEME_ID, DEFAULT_THEME_ID, findTheme, resolveThemeId } from "@/themes/registry";

/** The user's own choices on this device; a missing field means "never chosen here". */
export interface StoredChoices {
  theme?: string;
  locale?: Locale;
}

/** Preferences as the API stores them (docs/adr/0003); null means never chosen. */
export interface ServerPreferences {
  theme: string | null;
  locale: string | null;
}

export const PREFERENCES_STORAGE_KEY = "kanban_prefs";

export function loadChoices(): StoredChoices {
  try {
    const raw = window.localStorage.getItem(PREFERENCES_STORAGE_KEY);
    const parsed = raw ? (JSON.parse(raw) as Record<string, unknown>) : {};
    return {
      theme: typeof parsed.theme === "string" ? parsed.theme : undefined,
      locale: isLocale(parsed.locale) ? parsed.locale : undefined,
    };
  } catch {
    return {};
  }
}

export function saveChoices(choices: StoredChoices) {
  window.localStorage.setItem(PREFERENCES_STORAGE_KEY, JSON.stringify(choices));
}

/**
 * The Theme to show: the chosen one when it is registered; with no choice, the dark Theme when the system prefers
 * dark and that Theme exists; otherwise Default.
 */
export function effectiveTheme(choices: StoredChoices, systemPrefersDark: boolean): string {
  if (choices.theme) {
    return resolveThemeId(choices.theme);
  }
  return systemPrefersDark && findTheme(DARK_THEME_ID) ? DARK_THEME_ID : DEFAULT_THEME_ID;
}

export function effectiveLocale(choices: StoredChoices, browserLanguage: string | undefined): Locale {
  return choices.locale ?? detectLocale(browserLanguage);
}

/**
 * Merges what the server returned at sign-in with this device's choices (docs/adr/0003): a value on the server
 * wins and is copied here; where the server has none, this device's choice is kept and `push` carries it back.
 */
export function mergeWithServer(
  local: StoredChoices,
  server: ServerPreferences | null | undefined
): { choices: StoredChoices; push: ServerPreferences | null } {
  const serverTheme = server?.theme ?? undefined;
  const serverLocale = isLocale(server?.locale) ? server.locale : undefined;
  const choices: StoredChoices = {
    theme: serverTheme ?? local.theme,
    locale: serverLocale ?? local.locale,
  };
  const needsPush = (!serverTheme && !!local.theme) || (!serverLocale && !!local.locale);
  return {
    choices,
    push: needsPush ? { theme: choices.theme ?? null, locale: choices.locale ?? null } : null,
  };
}
