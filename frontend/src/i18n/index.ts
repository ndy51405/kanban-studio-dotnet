import { en, type MessageKey, type Messages } from "./en";
import { zhTW } from "./zh-TW";

export type { MessageKey, Messages };

/** The interface languages (docs/adr/0002). */
export const LOCALES = ["zh-TW", "en"] as const;
export type Locale = (typeof LOCALES)[number];

const DICTIONARIES: Record<Locale, Messages> = { "zh-TW": zhTW, en };

export const isLocale = (value: unknown): value is Locale =>
  typeof value === "string" && (LOCALES as readonly string[]).includes(value);

/** First visit: Traditional Chinese for any zh-* browser language, English for everything else. */
export const detectLocale = (language: string | undefined): Locale =>
  language?.toLowerCase().startsWith("zh") ? "zh-TW" : "en";

export type Translate = (key: MessageKey, values?: Record<string, string | number>) => string;

/** Looks up `key` in `locale`'s dictionary and fills each `{name}` from `values`. */
export const translate = (locale: Locale, key: MessageKey, values?: Record<string, string | number>): string => {
  const template = DICTIONARIES[locale][key] ?? en[key];
  return values
    ? template.replace(/\{(\w+)\}/g, (match, name: string) => (name in values ? String(values[name]) : match))
    : template;
};
