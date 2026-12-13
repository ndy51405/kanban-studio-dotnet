import type { BoardData } from "./kanban";

export interface LoginPayload {
  username: string;
  password: string;
}

/** What the API returns on sign-in: the JWT to send as a Bearer token. */
export interface Session {
  username: string;
  token: string;
  expiresAt: string;
}

export const SESSION_STORAGE_KEY = "kanban_session";

/** Fired on window when the API rejects the stored token (expired or invalid). */
export const UNAUTHORIZED_EVENT = "kanban:unauthorized";

export function loadSession(): Session | null {
  const raw = window.localStorage.getItem(SESSION_STORAGE_KEY);
  if (!raw) return null;
  try {
    const session = JSON.parse(raw) as Session;
    if (!session.token || Date.parse(session.expiresAt) <= Date.now()) {
      clearSession();
      return null;
    }
    return session;
  } catch {
    clearSession();
    return null;
  }
}

export function saveSession(session: Session) {
  window.localStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session));
}

export function clearSession() {
  window.localStorage.removeItem(SESSION_STORAGE_KEY);
}

async function errorFrom(res: Response, fallback: string): Promise<Error> {
  const errorData = await res.json().catch(() => ({}));
  return new Error(errorData.detail || fallback);
}

/** fetch for protected endpoints: adds the Bearer token and signs out on 401. */
async function authFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  const session = loadSession();
  if (session) {
    headers.set("Authorization", `Bearer ${session.token}`);
  }

  const res = await fetch(path, { ...init, headers });
  if (res.status === 401) {
    clearSession();
    window.dispatchEvent(new Event(UNAUTHORIZED_EVENT));
    throw new Error("Your session has expired. Please sign in again.");
  }
  return res;
}

export async function loginUser(payload: LoginPayload): Promise<Session> {
  const res = await fetch("/api/auth/login", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  });

  if (!res.ok) {
    throw await errorFrom(res, "Invalid username or password");
  }

  return res.json();
}

export async function registerUser(payload: LoginPayload): Promise<Session> {
  const res = await fetch("/api/auth/register", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  });

  if (!res.ok) {
    throw await errorFrom(res, "Could not create the account");
  }

  return res.json();
}

export async function fetchKanbanBoard(): Promise<BoardData> {
  const res = await authFetch("/api/kanban");
  if (!res.ok) {
    throw await errorFrom(res, "Failed to load kanban board");
  }
  return res.json();
}

export async function updateKanbanBoard(board: BoardData): Promise<BoardData> {
  const res = await authFetch("/api/kanban", {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(board),
  });

  if (!res.ok) {
    throw await errorFrom(res, "Failed to save kanban board");
  }

  return res.json();
}

export interface ChatMessage {
  role: "user" | "assistant";
  content: string;
}

export interface AIChatRequest {
  message: string;
  history?: ChatMessage[];
}

export interface AIChatResponse {
  reply: string;
  board?: BoardData | null;
}

export async function sendChatMessage(
  payload: AIChatRequest
): Promise<AIChatResponse> {
  const res = await authFetch("/api/chat", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  });

  if (!res.ok) {
    throw await errorFrom(res, "Failed to communicate with AI");
  }

  return res.json();
}

/** Replaces the signed-in tenant's board with the sample data and returns it. */
export async function resetKanbanBoard(): Promise<BoardData> {
  const res = await authFetch("/api/kanban/reset", { method: "POST" });
  if (!res.ok) {
    throw await errorFrom(res, "Failed to reset the board");
  }
  return res.json();
}
