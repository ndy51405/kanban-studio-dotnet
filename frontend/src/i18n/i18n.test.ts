import { describe, expect, it } from "vitest";
import { detectLocale, isLocale, translate } from "./index";
import { en } from "./en";
import { zhTW } from "./zh-TW";

const placeholders = (text: string) => [...text.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort();

describe("dictionaries", () => {
  it("have the same keys", () => {
    expect(Object.keys(zhTW).sort()).toEqual(Object.keys(en).sort());
  });

  it("use the same placeholders for each key", () => {
    for (const key of Object.keys(en) as (keyof typeof en)[]) {
      expect({ key, names: placeholders(zhTW[key]) }).toEqual({ key, names: placeholders(en[key]) });
    }
  });

  it("have no empty strings", () => {
    for (const text of [...Object.values(en), ...Object.values(zhTW)]) expect(text.trim()).not.toBe("");
  });
});

describe("translate", () => {
  it("fills placeholders", () => {
    expect(translate("en", "chat.usageLeft", { left: 3, limit: 10 })).toBe("AI requests left today: 3 / 10");
    expect(translate("zh-TW", "chat.usageLeft", { left: 3, limit: 10 })).toBe("今天剩下的 AI 次數：3 / 10");
  });

  it("leaves a placeholder without a value as it is", () => {
    expect(translate("en", "chat.resetsAt")).toBe("Resets at {time}");
  });
});

describe("detectLocale", () => {
  it.each([
    ["zh-TW", "zh-TW"],
    ["zh-HK", "zh-TW"],
    ["zh", "zh-TW"],
    ["zh-CN", "zh-TW"],
    ["en-US", "en"],
    ["ja", "en"],
    [undefined, "en"],
  ])("%s gives %s", (language, expected) => {
    expect(detectLocale(language)).toBe(expected);
  });
});

describe("isLocale", () => {
  it("accepts only the supported Locales", () => {
    expect(isLocale("zh-TW")).toBe(true);
    expect(isLocale("en")).toBe(true);
    expect(isLocale("zh-tw")).toBe(false);
    expect(isLocale("fr")).toBe(false);
    expect(isLocale(null)).toBe(false);
  });
});
