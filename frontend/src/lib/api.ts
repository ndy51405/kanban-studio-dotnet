import type { BoardData, Card, Column } from "./kanban";
import type { Locale } from "@/i18n";
import type { ServerPreferences } from "@/preferences/preferences";

export interface LoginPayload {
  username: string;
  password: string;
}

export interface RegisterPayload extends LoginPayload {
  /** The interface Locale; the new Sample Board is written in it. */
  locale: Locale;
}

/** What the API returns on sign-in: the JWT to send as a Bearer token. */
export interface Session {
  username: string;
  token: string;
  expiresAt: string;
  /** A Guest: no password yet, can save the board as an account (docs/adr/0005). Absent in older sessions. */
  isGuest?: boolean;
  /** The user's saved Theme and Locale at sign-in; each is null when never chosen. */
  preferences?: ServerPreferences;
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

/** An error response from the API; `status` is the HTTP status code. */
export class ApiError extends Error {
  readonly status: number;

  constructor(message: string, status: number) {
    super(message);
    this.name = "ApiError";
    this.status = status;
  }
}

/** A 409: the card or column changed since it was loaded. `current` is what the server has now. */
export class ConflictError<T> extends ApiError {
  readonly current: T;

  constructor(message: string, current: T) {
    super(message, 409);
    this.name = "ConflictError";
    this.current = current;
  }
}

async function errorFrom(res: Response, fallback: string): Promise<ApiError> {
  const errorData = await res.json().catch(() => ({}));
  return new ApiError(errorData.detail || fallback, res.status);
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

export async function registerUser(payload: RegisterPayload): Promise<Session> {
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

/** Starts a Guest session with its own Sample Board, written in `locale` (docs/adr/0005). */
export async function startGuest(locale: Locale): Promise<Session> {
  const res = await fetch("/api/auth/guest", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ locale }),
  });

  if (!res.ok) {
    throw await errorFrom(res, "Could not start a guest session");
  }

  return res.json();
}

/** Turns the signed-in Guest into a Registered User with this name and password; returns the new session. */
export async function upgradeGuest(payload: LoginPayload): Promise<Session> {
  const res = await authFetch("/api/auth/upgrade", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  });

  if (!res.ok) {
    throw await errorFrom(res, "Could not save the account");
  }

  return res.json();
}

/** Loads a board with the versions of its cards and columns; without an id, the tenant's (only) board. */
export async function fetchKanbanBoard(boardId?: number): Promise<BoardData> {
  let id = boardId;
  if (id === undefined) {
    const res = await authFetch("/api/boards");
    if (!res.ok) {
      throw await errorFrom(res, "Failed to load kanban board");
    }
    const boards: { id: number }[] = await res.json();
    if (boards.length === 0) {
      throw new ApiError("Board not found", 404);
    }
    id = boards[0].id;
  }

  const res = await authFetch(`/api/boards/${id}`);
  if (!res.ok) {
    throw await errorFrom(res, "Failed to load kanban board");
  }
  return res.json();
}

/** Changes one card or column. Throws a ConflictError when `version` is no longer the current one. */
async function changeBoard(method: string, path: string, body?: object, version?: number): Promise<Response> {
  const headers: Record<string, string> = {};
  if (body) headers["Content-Type"] = "application/json";
  if (version !== undefined) headers["If-Match"] = `"${version}"`;

  const res = await authFetch(`/api/boards/${path}`, {
    method,
    headers,
    body: body && JSON.stringify(body),
  });
  if (res.status === 409) {
    const { detail, current } = await res.json();
    throw new ConflictError(detail, current);
  }
  if (!res.ok) {
    throw await errorFrom(res, "Failed to save the change");
  }
  return res;
}

const cardPath = (boardId: number, cardId: string) => `${boardId}/cards/${encodeURIComponent(cardId)}`;

/** Adds a card at the end of a column. */
export async function createCard(
  boardId: number,
  card: { id: string; columnId: string; title: string; details: string }
): Promise<Card> {
  return (await changeBoard("POST", `${boardId}/cards`, card)).json();
}

export async function updateCard(
  boardId: number,
  cardId: string,
  changes: Partial<Pick<Card, "title" | "details">>,
  version: number
): Promise<Card> {
  return (await changeBoard("PATCH", cardPath(boardId, cardId), changes, version)).json();
}

/** Moves a card between two neighbours; `beforeId` is the card above it and `afterId` the one below. */
export async function moveCardTo(
  boardId: number,
  cardId: string,
  target: { columnId: string; beforeId: string | null; afterId: string | null },
  version: number
): Promise<Card> {
  return (await changeBoard("POST", `${cardPath(boardId, cardId)}/move`, target, version)).json();
}

export async function deleteCard(boardId: number, cardId: string, version: number): Promise<void> {
  await changeBoard("DELETE", cardPath(boardId, cardId), undefined, version);
}

export async function updateColumn(
  boardId: number,
  columnId: string,
  changes: Pick<Column, "title">,
  version: number
): Promise<Omit<Column, "cardIds">> {
  return (await changeBoard("PATCH", `${boardId}/columns/${encodeURIComponent(columnId)}`, changes, version)).json();
}

export interface ChatMessage {
  role: "user" | "assistant";
  content: string;
}

export interface AIChatRequest {
  message: string;
  history?: ChatMessage[];
  /** The interface Locale; the AI replies in it. */
  locale?: Locale;
}

/** The signed-in tenant's AI chat quota and the chat limits (GET /api/chat/usage). */
export interface ChatUsage {
  usedToday: number;
  dailyLimit: number;
  remainingToday: number;
  /** ISO timestamp of the next UTC midnight, when the daily quota resets. */
  resetsAt: string;
  messageMaxChars: number;
  historyMaxMessages: number;
  historyMaxTotalChars: number;
}

export interface AIChatResponse {
  reply: string;
  board?: BoardData | null;
  /** A non-error note, e.g. the AI's board change was invalid and not saved. */
  notice?: string | null;
  usage?: ChatUsage | null;
}

/** A failed chat request; `usage` is set when the server reported the quota (daily quota 429, 500). */
export class ChatError extends ApiError {
  readonly usage?: ChatUsage;

  constructor(message: string, status: number, usage?: ChatUsage) {
    super(message, status);
    this.name = "ChatError";
    this.usage = usage;
  }
}

export async function fetchChatUsage(): Promise<ChatUsage> {
  const res = await authFetch("/api/chat/usage");
  if (!res.ok) {
    throw await errorFrom(res, "Failed to load AI usage");
  }
  return res.json();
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
    const errorData = await res.json().catch(() => ({}));
    throw new ChatError(
      errorData.detail || "Failed to communicate with AI",
      res.status,
      errorData.usage ?? undefined
    );
  }

  return res.json();
}

/** Replaces the signed-in tenant's board with the sample data, written in `locale`, and returns it. */
export async function resetKanbanBoard(locale: Locale): Promise<BoardData> {
  const res = await authFetch("/api/kanban/reset", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ locale }),
  });
  if (!res.ok) {
    throw await errorFrom(res, "Failed to reset the board");
  }
  return res.json();
}

/**
 * Restores the board as it was before the last AI change and returns it.
 * Only one level is kept; throws an ApiError with status 404 when there is nothing to undo.
 */
export async function undoAiBoardChange(): Promise<BoardData> {
  const res = await authFetch("/api/kanban/undo-ai", { method: "POST" });
  if (!res.ok) {
    throw await errorFrom(res, "There is no AI change to undo.");
  }
  return res.json();
}

/** Replaces the signed-in user's saved Theme and Locale (docs/adr/0003). */
export async function savePreferences(preferences: ServerPreferences): Promise<ServerPreferences> {
  const res = await authFetch("/api/me/preferences", {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(preferences),
  });
  if (!res.ok) {
    throw await errorFrom(res, "Failed to save preferences");
  }
  return res.json();
}
