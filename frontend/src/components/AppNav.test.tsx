import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AppNav } from "@/components/AppNav";
import { PreferencesProvider } from "@/preferences/PreferencesProvider";
import { PREFERENCES_STORAGE_KEY } from "@/preferences/preferences";
import { SESSION_STORAGE_KEY } from "@/lib/api";

const renderNav = (props: Parameters<typeof AppNav>[0] = {}) =>
  render(
    <PreferencesProvider>
      <AppNav {...props} />
    </PreferencesProvider>
  );

const storedChoices = () => JSON.parse(window.localStorage.getItem(PREFERENCES_STORAGE_KEY) ?? "{}");

describe("AppNav", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.restoreAllMocks();
  });

  it("shows the brand, Locale switch and Theme menu, and no user menu when signed out", () => {
    renderNav();
    expect(screen.getByText("Andy's Kanban Studio")).toBeInTheDocument();
    expect(screen.getByRole("group", { name: "Language" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Theme: Default" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /account menu/i })).not.toBeInTheDocument();
  });

  it("switches the interface to Traditional Chinese and remembers it", async () => {
    renderNav();
    await userEvent.click(screen.getByRole("button", { name: "Traditional Chinese" }));

    expect(screen.getByRole("group", { name: "語言" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "繁體中文" })).toHaveAttribute("aria-pressed", "true");
    expect(document.documentElement.lang).toBe("zh-TW");
    expect(storedChoices()).toMatchObject({ locale: "zh-TW" });
  });

  it("picks a Theme from the menu and puts it on the page", async () => {
    renderNav();
    await userEvent.click(screen.getByRole("button", { name: "Theme: Default" }));
    const menu = screen.getByRole("menu", { name: "Theme" });
    await userEvent.click(within(menu).getByRole("menuitemradio", { name: /default/i }));

    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    expect(document.documentElement.dataset.theme).toBe("default");
    expect(storedChoices()).toMatchObject({ theme: "default" });
  });

  it("closes a menu on Escape", async () => {
    renderNav();
    await userEvent.click(screen.getByRole("button", { name: "Theme: Default" }));
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
  });

  it("shows the username on the account menu, with Log out inside", async () => {
    const onLogout = vi.fn();
    renderNav({ username: "andy", onLogout });

    const account = screen.getByRole("button", { name: "Account menu for andy" });
    expect(account).toHaveTextContent("andy");
    await userEvent.click(account);
    await userEvent.click(screen.getByRole("menuitem", { name: "Log out" }));

    expect(onLogout).toHaveBeenCalledTimes(1);
  });

  it("saves a choice to the server when signed in", async () => {
    window.localStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({ username: "andy", token: "jwt", expiresAt: "2099-01-01T00:00:00Z" })
    );
    const fetchSpy = vi.spyOn(global, "fetch").mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({ theme: null, locale: "zh-TW" }),
    } as Response);
    renderNav({ username: "andy" });

    await userEvent.click(screen.getByRole("button", { name: "Traditional Chinese" }));

    expect(fetchSpy).toHaveBeenCalledWith(
      "/api/me/preferences",
      expect.objectContaining({ method: "PUT", body: JSON.stringify({ theme: null, locale: "zh-TW" }) })
    );
  });

  it("does not call the server when signed out", async () => {
    const fetchSpy = vi.spyOn(global, "fetch");
    renderNav();
    await userEvent.click(screen.getByRole("button", { name: "Traditional Chinese" }));
    expect(fetchSpy).not.toHaveBeenCalled();
  });
});
