import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import App from "@/App";
import { SESSION_STORAGE_KEY } from "@/lib/api";
import { initialData } from "@/lib/kanban";

const guestSession = {
  username: "guest-a1b2c3d4",
  token: "guest-token",
  expiresAt: "2099-01-01T00:00:00Z",
  isGuest: true,
  preferences: { theme: null, locale: null },
};

const savedSession = {
  username: "keeper",
  token: "keeper-token",
  expiresAt: "2099-01-01T00:00:00Z",
  isGuest: false,
  preferences: { theme: null, locale: null },
};

const json = (status: number, body: unknown) =>
  ({ ok: status < 400, status, json: async () => body }) as Response;

const storedSession = () => JSON.parse(window.localStorage.getItem(SESSION_STORAGE_KEY) ?? "null");

/** The API as the Guest flow sees it; `upgradeStatus` picks what POST /api/auth/upgrade answers. */
function mockApi(upgradeStatus: 200 | 409 = 200) {
  return vi.spyOn(global, "fetch").mockImplementation(async (url) => {
    const path = typeof url === "string" ? url : url.toString();
    if (path === "/api/auth/guest") return json(201, guestSession);
    if (path === "/api/auth/upgrade") {
      return upgradeStatus === 200 ? json(200, savedSession) : json(409, { detail: "That username is already taken." });
    }
    if (path === "/api/boards") return json(200, [{ id: 7 }]);
    if (path.startsWith("/api/boards/")) return json(200, { ...initialData, id: 7 });
    return json(200, {});
  });
}

const openAccountMenu = async (name: string) =>
  userEvent.click(await screen.findByRole("button", { name: `Account menu for ${name}` }));

describe("Guest sign-in (docs/adr/0005)", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.restoreAllMocks();
  });

  it("starts a Guest session in the interface Locale and shows the board", async () => {
    const fetchSpy = mockApi();
    render(<App />);

    await userEvent.click(screen.getByRole("button", { name: /try it as a guest/i }));

    expect(await screen.findAllByTestId(/column-/i)).toHaveLength(5);
    expect(fetchSpy).toHaveBeenCalledWith(
      "/api/auth/guest",
      expect.objectContaining({ method: "POST", body: JSON.stringify({ locale: "en" }) })
    );
    expect(storedSession()).toMatchObject({ username: "guest-a1b2c3d4", isGuest: true });
    // The nav says "Guest", never the generated name.
    const account = screen.getByRole("button", { name: "Account menu for Guest" });
    expect(account).not.toHaveTextContent("guest-a1b2c3d4");
  });

  it("asks before a Guest logs out, and Cancel keeps the session", async () => {
    window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(guestSession));
    mockApi();
    render(<App />);

    await openAccountMenu("Guest");
    await userEvent.click(screen.getByRole("menuitem", { name: "Log out" }));
    const dialog = screen.getByRole("dialog", { name: "Log out of the guest board?" });
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(storedSession()).toMatchObject({ isGuest: true });
  });

  it("logs a Guest out only after they confirm", async () => {
    window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(guestSession));
    mockApi();
    render(<App />);

    await openAccountMenu("Guest");
    await userEvent.click(screen.getByRole("menuitem", { name: "Log out" }));
    await userEvent.click(screen.getByRole("button", { name: "Log out anyway" }));

    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(storedSession()).toBeNull();
  });

  it("saves the Guest as an account from the logout question, then logs out without asking", async () => {
    window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(guestSession));
    const fetchSpy = mockApi();
    render(<App />);

    await openAccountMenu("Guest");
    await userEvent.click(screen.getByRole("menuitem", { name: "Log out" }));
    await userEvent.click(screen.getByRole("button", { name: "Save as account" }));
    const dialog = screen.getByRole("dialog", { name: "Save as account" });
    await userEvent.type(within(dialog).getByLabelText(/username/i), "keeper");
    await userEvent.type(within(dialog).getByLabelText(/password/i), "s3cure-pass");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save account" }));

    expect(await screen.findByRole("button", { name: "Account menu for keeper" })).toBeInTheDocument();
    const [, init] = fetchSpy.mock.calls.find(([url]) => url === "/api/auth/upgrade")!;
    expect(new Headers(init?.headers).get("Authorization")).toBe("Bearer guest-token");
    expect(init?.body).toBe(JSON.stringify({ username: "keeper", password: "s3cure-pass" }));
    expect(storedSession()).toMatchObject({ username: "keeper", isGuest: false, token: "keeper-token" });

    await openAccountMenu("keeper");
    await userEvent.click(screen.getByRole("menuitem", { name: "Log out" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
  });

  it("shows why saving failed and stays a Guest", async () => {
    window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(guestSession));
    mockApi(409);
    render(<App />);

    await openAccountMenu("Guest");
    await userEvent.click(screen.getByRole("menuitem", { name: "Save as account" }));
    const dialog = screen.getByRole("dialog", { name: "Save as account" });
    await userEvent.type(within(dialog).getByLabelText(/username/i), "user");
    await userEvent.type(within(dialog).getByLabelText(/password/i), "s3cure-pass");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save account" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent("That username is already taken.");
    expect(storedSession()).toMatchObject({ isGuest: true });
  });

  it("shows no Save as account for a Registered User", async () => {
    window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(savedSession));
    mockApi();
    render(<App />);

    await openAccountMenu("keeper");

    expect(screen.queryByRole("menuitem", { name: "Save as account" })).not.toBeInTheDocument();
  });
});
