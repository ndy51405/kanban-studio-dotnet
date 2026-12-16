import { beforeEach, describe, expect, it } from "vitest";
import {
  effectiveLocale,
  effectiveTheme,
  loadChoices,
  mergeWithServer,
  PREFERENCES_STORAGE_KEY,
  saveChoices,
} from "./preferences";

describe("stored choices", () => {
  beforeEach(() => window.localStorage.clear());

  it("round-trips through localStorage", () => {
    saveChoices({ theme: "default", locale: "zh-TW" });
    expect(loadChoices()).toEqual({ theme: "default", locale: "zh-TW" });
  });

  it("drops what it cannot read", () => {
    window.localStorage.setItem(PREFERENCES_STORAGE_KEY, JSON.stringify({ theme: 7, locale: "fr" }));
    expect(loadChoices()).toEqual({ theme: undefined, locale: undefined });
    window.localStorage.setItem(PREFERENCES_STORAGE_KEY, "{not json");
    expect(loadChoices()).toEqual({});
  });
});

describe("effectiveTheme", () => {
  it("uses the chosen Theme", () => {
    expect(effectiveTheme({ theme: "default" }, true)).toBe("default");
  });

  it("falls back to Default for a Theme this build does not have", () => {
    expect(effectiveTheme({ theme: "retired-theme" }, false)).toBe("default");
  });

  it("follows the system with no choice: Space when it prefers dark, else Default", () => {
    expect(effectiveTheme({}, false)).toBe("default");
    expect(effectiveTheme({}, true)).toBe("space");
  });

  it("keeps a chosen light Theme on a dark system", () => {
    expect(effectiveTheme({ theme: "origami" }, true)).toBe("origami");
  });
});

describe("effectiveLocale", () => {
  it("prefers the choice over the browser language", () => {
    expect(effectiveLocale({ locale: "en" }, "zh-TW")).toBe("en");
  });

  it("follows the browser language with no choice", () => {
    expect(effectiveLocale({}, "zh-TW")).toBe("zh-TW");
    expect(effectiveLocale({}, "de-DE")).toBe("en");
  });
});

describe("mergeWithServer (docs/adr/0003)", () => {
  it("lets saved server values win, with nothing to push", () => {
    const result = mergeWithServer({ theme: "default", locale: "en" }, { theme: "forest", locale: "zh-TW" });
    expect(result.choices).toEqual({ theme: "forest", locale: "zh-TW" });
    expect(result.push).toBeNull();
  });

  it("keeps this device's choice where the server has none, and pushes it", () => {
    const result = mergeWithServer({ theme: "default", locale: "zh-TW" }, { theme: null, locale: null });
    expect(result.choices).toEqual({ theme: "default", locale: "zh-TW" });
    expect(result.push).toEqual({ theme: "default", locale: "zh-TW" });
  });

  it("mixes per field", () => {
    const result = mergeWithServer({ locale: "en" }, { theme: "space", locale: null });
    expect(result.choices).toEqual({ theme: "space", locale: "en" });
    expect(result.push).toEqual({ theme: "space", locale: "en" });
  });

  it("pushes nothing when neither side has chosen", () => {
    expect(mergeWithServer({}, { theme: null, locale: null }).push).toBeNull();
    expect(mergeWithServer({}, undefined).push).toBeNull();
  });

  it("ignores a Locale the server sends that this build does not know", () => {
    expect(mergeWithServer({ locale: "en" }, { theme: null, locale: "fr" }).choices.locale).toBe("en");
  });
});
