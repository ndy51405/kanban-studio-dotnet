import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import App from "@/App";
import { SESSION_STORAGE_KEY } from "@/lib/api";
import { initialData } from "@/lib/kanban";

const validSession = {
  username: "user",
  token: "valid-token",
  expiresAt: "2099-01-01T00:00:00Z",
};

const storeSession = (session: object) =>
  window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session));

describe("Home Page Authentication Flow", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.restoreAllMocks();

    vi.spyOn(global, "fetch").mockImplementation(async (url, init) => {
      const urlStr = typeof url === "string" ? url : url.toString();
      if (urlStr.includes("/api/auth/login")) {
        const body = JSON.parse(init?.body as string);
        if (body.username === "user" && body.password === "password") {
          return { ok: true, status: 200, json: async () => validSession } as Response;
        }
        return {
          ok: false,
          status: 401,
          json: async () => ({ detail: "Invalid username or password" }),
        } as Response;
      }
      if (urlStr.startsWith("/api/boards")) {
        const auth = new Headers(init?.headers).get("Authorization");
        if (auth !== "Bearer valid-token") {
          return { ok: false, status: 401, json: async () => ({}) } as Response;
        }
        return { ok: true, status: 200, json: async () => (urlStr === "/api/boards" ? [{ id: 7 }] : { ...initialData, id: 7 }) } as Response;
      }
      return { ok: true, status: 200, json: async () => ({}) } as Response;
    });
  });

  it("renders the login form when unauthenticated", () => {
    render(<App />);
    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: /kanban studio/i, level: 1 })).not.toBeInTheDocument();
  });

  it("authenticates, stores the token and shows the board", async () => {
    render(<App />);

    await userEvent.type(screen.getByLabelText(/username/i), "user");
    await userEvent.type(screen.getByLabelText(/password/i), "password");
    await userEvent.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findAllByTestId(/column-/i)).toHaveLength(5);
    expect(screen.getByRole("heading", { name: "AI-Powered Kanban" })).toBeInTheDocument();
    expect(JSON.parse(window.localStorage.getItem(SESSION_STORAGE_KEY)!)).toEqual(validSession);
  });

  it("displays error and remains on login form when credentials are invalid", async () => {
    render(<App />);

    await userEvent.type(screen.getByLabelText(/username/i), "admin");
    await userEvent.type(screen.getByLabelText(/password/i), "wrongpass");
    await userEvent.click(screen.getByRole("button", { name: /sign in/i }));

    expect(await screen.findByRole("alert")).toHaveTextContent(/invalid username or password/i);
    expect(screen.queryByRole("heading", { name: "AI-Powered Kanban" })).not.toBeInTheDocument();
    expect(window.localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });

  it("logs out and returns to the login form when clicking Log out", async () => {
    storeSession(validSession);
    render(<App />);

    // Log out sits in the account menu at the right of the navigation bar.
    await userEvent.click(await screen.findByRole("button", { name: /account menu for user/i }));
    await userEvent.click(screen.getByRole("menuitem", { name: /log out/i }));

    expect(await screen.findByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(window.localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });

  it("automatically loads the board if a session exists in localStorage", async () => {
    storeSession(validSession);
    render(<App />);

    expect(await screen.findAllByTestId(/column-/i)).toHaveLength(5);
    expect(screen.getByRole("heading", { name: "AI-Powered Kanban" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: /sign in/i })).not.toBeInTheDocument();
  });

  it("ignores an expired session", () => {
    storeSession({ ...validSession, expiresAt: "2000-01-01T00:00:00Z" });
    render(<App />);

    expect(screen.getByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(window.localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });

  it("returns to sign-in when the API rejects the token", async () => {
    storeSession({ ...validSession, token: "revoked-token" });
    render(<App />);

    expect(await screen.findByRole("heading", { name: /sign in/i })).toBeInTheDocument();
    expect(window.localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });
});
