import { vi } from "vitest";
import {
  fetchKanbanBoard,
  loadSession,
  loginUser,
  saveSession,
  sendChatMessage,
  UNAUTHORIZED_EVENT,
  updateKanbanBoard,
} from "./api";
import { initialData } from "./kanban";

describe("api client", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  describe("loginUser", () => {
    it("returns the session on successful login", async () => {
      const session = { username: "user", token: "jwt", expiresAt: "2099-01-01T00:00:00Z" };
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: true,
        json: async () => session,
      } as Response);

      const res = await loginUser({ username: "user", password: "password" });
      expect(res).toEqual(session);
      expect(global.fetch).toHaveBeenCalledWith(
        "/api/auth/login",
        expect.objectContaining({
          method: "POST",
          body: JSON.stringify({ username: "user", password: "password" }),
        })
      );
    });

    it("throws error with detail message on failed login", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: false,
        json: async () => ({ detail: "Invalid username or password" }),
      } as Response);

      await expect(
        loginUser({ username: "user", password: "wrong" })
      ).rejects.toThrow("Invalid username or password");
    });
  });

  describe("fetchKanbanBoard", () => {
    it("fetches board data successfully", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: true,
        json: async () => initialData,
      } as Response);

      const data = await fetchKanbanBoard();
      expect(data).toEqual(initialData);
      expect(global.fetch).toHaveBeenCalledWith("/api/kanban", expect.anything());
    });

    it("throws error when fetching fails", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: false,
        json: async () => ({ detail: "Database error" }),
      } as Response);

      await expect(fetchKanbanBoard()).rejects.toThrow("Database error");
    });
  });

  describe("updateKanbanBoard", () => {
    it("persists board data successfully via PUT", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: true,
        json: async () => initialData,
      } as Response);

      const data = await updateKanbanBoard(initialData);
      expect(data).toEqual(initialData);
      expect(global.fetch).toHaveBeenCalledWith(
        "/api/kanban",
        expect.objectContaining({
          method: "PUT",
          body: JSON.stringify(initialData),
        })
      );
    });

    it("throws error when update fails", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: false,
        json: async () => ({ detail: "Validation failed" }),
      } as Response);

      await expect(updateKanbanBoard(initialData)).rejects.toThrow(
        "Validation failed"
      );
    });
  });

  describe("sendChatMessage", () => {
    it("sends chat message and returns response", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: true,
        json: async () => ({ reply: "Hello from AI", board: null }),
      } as Response);

      const res = await sendChatMessage({
        message: "Hi AI",
        history: [{ role: "user", content: "Hi AI" }],
      });
      expect(res).toEqual({ reply: "Hello from AI", board: null });
      expect(global.fetch).toHaveBeenCalledWith(
        "/api/chat",
        expect.objectContaining({
          method: "POST",
          body: JSON.stringify({
            message: "Hi AI",
            history: [{ role: "user", content: "Hi AI" }],
          }),
        })
      );
    });

    it("throws error on failure", async () => {
      vi.spyOn(global, "fetch").mockResolvedValueOnce({
        ok: false,
        json: async () => ({ detail: "AI error" }),
      } as Response);

      await expect(sendChatMessage({ message: "test" })).rejects.toThrow(
        "AI error"
      );
    });
  });
});


describe("authenticated requests", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("sends the stored token as a Bearer header", async () => {
    saveSession({ username: "user", token: "abc", expiresAt: "2099-01-01T00:00:00Z" });
    vi.spyOn(global, "fetch").mockResolvedValueOnce({
      ok: true,
      status: 200,
      json: async () => initialData,
    } as Response);

    await fetchKanbanBoard();

    const init = vi.mocked(global.fetch).mock.calls[0][1];
    expect(new Headers(init?.headers).get("Authorization")).toBe("Bearer abc");
  });

  it("clears the session and signals sign-out on 401", async () => {
    saveSession({ username: "user", token: "abc", expiresAt: "2099-01-01T00:00:00Z" });
    vi.spyOn(global, "fetch").mockResolvedValueOnce({
      ok: false,
      status: 401,
      json: async () => ({}),
    } as Response);
    const listener = vi.fn();
    window.addEventListener(UNAUTHORIZED_EVENT, listener);

    await expect(fetchKanbanBoard()).rejects.toThrow(/session has expired/i);

    expect(loadSession()).toBeNull();
    expect(listener).toHaveBeenCalledTimes(1);
    window.removeEventListener(UNAUTHORIZED_EVENT, listener);
  });
});
