import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { translate, type Locale, type Translate } from "@/i18n";
import { findTheme } from "@/themes/registry";
import { loadSession, savePreferences } from "@/lib/api";
import {
  effectiveLocale,
  effectiveTheme,
  loadChoices,
  mergeWithServer,
  saveChoices,
  type ServerPreferences,
  type StoredChoices,
} from "./preferences";

interface PreferencesValue {
  theme: string;
  locale: Locale;
  setTheme: (theme: string) => void;
  setLocale: (locale: Locale) => void;
  /** Call after sign-in with the preferences the API returned (docs/adr/0003). */
  applyServerPreferences: (server: ServerPreferences | null | undefined) => void;
  t: Translate;
}

// Without a provider (component tests) the app renders in English with the Default theme.
const PreferencesContext = createContext<PreferencesValue>({
  theme: "default",
  locale: "en",
  setTheme: () => {},
  setLocale: () => {},
  applyServerPreferences: () => {},
  t: (key, values) => translate("en", key, values),
});

const DARK_QUERY = "(prefers-color-scheme: dark)";

const systemPrefersDark = () =>
  typeof window.matchMedia === "function" && window.matchMedia(DARK_QUERY).matches;

/** Sends the choices to the API when someone is signed in; a failure only costs the cross-device copy. */
function pushToServer(preferences: ServerPreferences) {
  if (!loadSession()) {
    return;
  }
  savePreferences(preferences).catch((err) => console.error("Failed to save preferences:", err));
}

export function PreferencesProvider({ children }: { children: ReactNode }) {
  const [choices, setChoices] = useState<StoredChoices>(loadChoices);
  // The latest choices, so the handlers below can save and push them outside a state updater.
  const choicesRef = useRef(choices);
  // Read once: the system setting only decides the first Theme, it is not followed live (docs/adr/0003).
  const [prefersDark] = useState(systemPrefersDark);

  const theme = effectiveTheme(choices, prefersDark);
  const locale = effectiveLocale(choices, navigator.language);

  useEffect(() => {
    const root = document.documentElement;
    root.dataset.theme = theme;
    root.style.colorScheme = findTheme(theme)?.colorScheme ?? "light";
  }, [theme]);

  useEffect(() => {
    document.documentElement.lang = locale;
  }, [locale]);

  const commit = useCallback((next: StoredChoices) => {
    choicesRef.current = next;
    setChoices(next);
    saveChoices(next);
  }, []);

  const choose = useCallback(
    (change: StoredChoices) => {
      const next = { ...choicesRef.current, ...change };
      commit(next);
      pushToServer({ theme: next.theme ?? null, locale: next.locale ?? null });
    },
    [commit]
  );

  const applyServerPreferences = useCallback(
    (server: ServerPreferences | null | undefined) => {
      const { choices: merged, push } = mergeWithServer(choicesRef.current, server);
      commit(merged);
      if (push) {
        pushToServer(push);
      }
    },
    [commit]
  );

  const value = useMemo<PreferencesValue>(
    () => ({
      theme,
      locale,
      setTheme: (id) => choose({ theme: id }),
      setLocale: (next) => choose({ locale: next }),
      applyServerPreferences,
      t: (key, values) => translate(locale, key, values),
    }),
    [theme, locale, choose, applyServerPreferences]
  );

  return <PreferencesContext.Provider value={value}>{children}</PreferencesContext.Provider>;
}

export const usePreferences = () => useContext(PreferencesContext);

/** The translate function for the current Locale. */
export const useT = () => useContext(PreferencesContext).t;
