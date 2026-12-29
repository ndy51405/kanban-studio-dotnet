import { vi } from "vitest";
import { initialData, type BoardData, type Card } from "@/lib/kanban";

export interface FakeRequest {
  method: string;
  path: string;
  body?: Record<string, unknown>;
  ifMatch: string | null;
}

const respond = (status: number, body?: unknown) =>
  ({ ok: status < 400, status, json: async () => body }) as Response;

/**
 * Replaces fetch with an in-memory /api/boards that checks versions like the real one. `intercept` answers a request
 * first when it returns a response. Any other path gets an empty 200.
 */
export function fakeBoardApi(
  start: BoardData = initialData,
  intercept?: (request: FakeRequest) => Response | Promise<Response> | undefined
) {
  let nextVersion = 100;
  const board: BoardData = structuredClone(start);
  board.id = 7;
  board.columns.forEach((column) => (column.version = nextVersion++));
  Object.values(board.cards).forEach((card) => (card.version = nextVersion++));
  const requests: FakeRequest[] = [];

  const remove = (id: string) =>
    board.columns.forEach((c) => (c.cardIds = c.cardIds.filter((cardId) => cardId !== id)));

  const answer = ({ method, path, body = {}, ifMatch }: FakeRequest): Response => {
    if (path === "/api/boards") return respond(200, [{ id: 7, name: "Kanban Studio" }]);
    if (path === "/api/boards/7") return respond(200, structuredClone(board));
    const [, kind, id, action] = path.match(/^\/api\/boards\/7\/(cards|columns)(?:\/([^/]+))?(?:\/(move))?$/) ?? [];
    if (!kind) return respond(200, {});

    if (method === "POST" && !id) {
      const { columnId, ...card } = body as Card & { columnId: string };
      board.cards[card.id] = { ...card, version: nextVersion++ };
      board.columns.find((c) => c.id === columnId)!.cardIds.push(card.id);
      return respond(201, { ...board.cards[card.id] });
    }

    const item = kind === "cards" ? board.cards[id] : board.columns.find((c) => c.id === id);
    if (!item) return respond(404, { detail: "Not found" });
    if (ifMatch === null) return respond(428, { detail: "No version" });
    if (ifMatch !== `"${item.version}"`) return respond(409, { detail: "Changed", current: { ...item } });

    if (method === "DELETE") {
      delete board.cards[id];
      remove(id);
      return respond(204);
    }
    if (action === "move") {
      const { columnId, beforeId } = body as { columnId: string; beforeId: string | null };
      remove(id);
      const target = board.columns.find((c) => c.id === columnId)!;
      target.cardIds.splice(beforeId ? target.cardIds.indexOf(beforeId) + 1 : 0, 0, id);
    } else {
      Object.assign(item, body);
    }
    item.version = nextVersion++;
    return respond(200, { ...item });
  };

  vi.spyOn(global, "fetch").mockImplementation(async (url, init) => {
    const request: FakeRequest = {
      method: init?.method ?? "GET",
      path: url.toString(),
      body: init?.body ? JSON.parse(init.body as string) : undefined,
      ifMatch: new Headers(init?.headers).get("If-Match"),
    };
    requests.push(request);
    return (await intercept?.(request)) ?? answer(request);
  });

  return {
    /** What the server has stored. */
    board,
    requests,
    /** The requests that changed something. */
    changes: () => requests.filter((r) => r.method !== "GET"),
    /** Changes a card as another tab would. */
    changeCardElsewhere: (id: string, changes: Partial<Card>) =>
      Object.assign(board.cards[id], changes, { version: nextVersion++ }),
    changeColumnElsewhere: (id: string, title: string) =>
      Object.assign(board.columns.find((c) => c.id === id)!, { title, version: nextVersion++ }),
  };
}
