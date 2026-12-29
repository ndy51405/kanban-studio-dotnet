import { useEffect, useRef, useState } from "react";
import {
  ConflictError,
  createCard,
  deleteCard as deleteCardRequest,
  fetchKanbanBoard,
  moveCardTo,
  resetKanbanBoard,
  updateCard,
  updateColumn,
} from "@/lib/api";
import {
  createId,
  initialData,
  moveCard as moveCardInColumns,
  type BoardData,
  type Card,
  type Column,
} from "@/lib/kanban";
import { MAX_CARDS } from "@/lib/limits";
import { usePreferences } from "@/preferences/PreferencesProvider";

/** The text fields a user changed; a field they left alone is missing. */
export type CardEdit = Partial<Pick<Card, "title" | "details">>;

/** How saving a card edit went. After "conflict" and "failed" the board shows the card without the edit. */
export type EditOutcome = { status: "saved" } | { status: "conflict"; current: Card } | { status: "failed" };

const withCard = (board: BoardData, id: string, changes: Partial<Card>): BoardData =>
  board.cards[id]
    ? { ...board, cards: { ...board.cards, [id]: { ...board.cards[id], ...changes } } }
    : board;

const withColumn = (board: BoardData, id: string, changes: Partial<Column>): BoardData => ({
  ...board,
  columns: board.columns.map((column) => (column.id === id ? { ...column, ...changes } : column)),
});

/**
 * The board and every change the user can make to it. A change shows at once and is then sent on its own, one request
 * at a time and in order, so that each one can carry the version the previous one returned. When a request fails, or
 * the server says the item was changed elsewhere, the board is loaded again once nothing is waiting to be sent.
 */
export function useBoard(initialBoard?: BoardData) {
  const { locale, t } = usePreferences();
  const [board, setBoardState] = useState<BoardData>(() => initialBoard || initialData);
  const [loading, setLoading] = useState(!initialBoard);
  const [error, setError] = useState<string | null>(null);
  const [resetting, setResetting] = useState(false);

  // The board as of now, for requests that start after the render that queued them.
  const latest = useRef(board);
  const queue = useRef<Promise<unknown>>(Promise.resolve());
  const waiting = useRef(0);
  const started = useRef(0);
  const stale = useRef(false);
  // The last title the server is known to have, by column id, while a column is being renamed.
  const savedTitles = useRef<Record<string, string>>({});

  const change = (update: (board: BoardData) => BoardData) => {
    latest.current = update(latest.current);
    setBoardState(latest.current);
  };

  useEffect(() => {
    if (initialBoard) {
      return;
    }
    let isMounted = true;
    fetchKanbanBoard()
      .then((data) => {
        if (isMounted) {
          change(() => data);
          setLoading(false);
        }
      })
      .catch((err) => {
        if (isMounted) {
          console.error("Failed to fetch board:", err);
          setError(t("board.loadFailed"));
          setLoading(false);
        }
      });

    return () => {
      isMounted = false;
    };
    // Loads once per mount; a Locale change must not refetch.
  }, [initialBoard]);

  /** Loads the board again, unless changes are waiting; the last of those does it then. */
  const reloadIfStale = async () => {
    while (stale.current && waiting.current === 0) {
      stale.current = false;
      const startedBefore = started.current;
      try {
        const data = await fetchKanbanBoard(latest.current.id);
        if (started.current === startedBefore) {
          savedTitles.current = {};
          change(() => data);
        } else {
          // A change was made meanwhile, which this copy may not have.
          stale.current = true;
        }
      } catch (err) {
        console.error("Failed to reload board:", err);
        setError((shown) => shown ?? t("board.loadFailed"));
      }
    }
  };

  /** Runs `job` after the ones before it. */
  const enqueue = async <T>(job: () => Promise<T>): Promise<T> => {
    waiting.current += 1;
    started.current += 1;
    const result = queue.current.then(job);
    queue.current = result.catch(() => {});
    try {
      return await result;
    } finally {
      waiting.current -= 1;
      void reloadIfStale();
    }
  };

  /** Loads the board again after something else changed it, such as the AI. */
  const refresh = async () => {
    stale.current = true;
    await reloadIfStale();
  };

  const boardId = () => {
    const id = latest.current.id;
    // Only the built-in sample data has none: the board has not loaded. The reload after this error loads it.
    if (id === undefined) throw new Error(t("board.loadFailed"));
    return id;
  };

  const showSaveError = (err: unknown) => {
    console.error("Failed to save the change:", err);
    // A 422 names the limit that was broken (e.g. a title too long), so show it.
    const reason = err instanceof Error && err.message ? ` ${err.message}` : "";
    setError(`${t("board.saveFailed")}${reason}`);
    stale.current = true;
  };

  /** Queues a change to an existing card, giving it the card's current version. */
  const saveCard = (cardId: string, send: (boardId: number, version: number) => Promise<Card | void>) =>
    enqueue(async () => {
      try {
        const saved = await send(boardId(), latest.current.cards[cardId]?.version ?? 0);
        // Only the version: the card may already show a later change that is still waiting.
        if (saved) change((prev) => withCard(prev, cardId, { version: saved.version }));
      } catch (err) {
        if (err instanceof ConflictError) {
          setError(t("board.changedElsewhere", { title: (err.current as Card).title }));
          stale.current = true;
        } else {
          showSaveError(err);
        }
      }
    });

  const moveCard = (cardId: string, overId: string) => {
    const columns = moveCardInColumns(latest.current.columns, cardId, overId);
    const column = columns.find((c) => c.cardIds.includes(cardId));
    if (columns === latest.current.columns || !column) {
      return;
    }
    change((prev) => ({ ...prev, columns }));

    const index = column.cardIds.indexOf(cardId);
    const target = {
      columnId: column.id,
      beforeId: column.cardIds[index - 1] ?? null,
      afterId: column.cardIds[index + 1] ?? null,
    };
    void saveCard(cardId, (id, version) => moveCardTo(id, cardId, target, version));
  };

  const deleteCard = (cardId: string) => {
    // Removed from the columns only, so that a request still waiting can update the version this delete needs.
    change((prev) => ({
      ...prev,
      columns: prev.columns.map((c) => ({ ...c, cardIds: c.cardIds.filter((id) => id !== cardId) })),
    }));
    void saveCard(cardId, async (id, version) => {
      await deleteCardRequest(id, cardId, version);
      change((prev) => ({
        ...prev,
        cards: Object.fromEntries(Object.entries(prev.cards).filter(([key]) => key !== cardId)),
      }));
    });
  };

  const addCard = (columnId: string, title: string, details: string) => {
    if (Object.keys(latest.current.cards).length >= MAX_CARDS) {
      setError(t("board.cardLimit", { max: MAX_CARDS }));
      return;
    }
    const card = { id: createId("card"), title, details: details || t("board.noDetails") };
    change((prev) => ({
      ...prev,
      cards: { ...prev.cards, [card.id]: card },
      columns: prev.columns.map((c) => (c.id === columnId ? { ...c, cardIds: [...c.cardIds, card.id] } : c)),
    }));
    void enqueue(async () => {
      try {
        const { version } = await createCard(boardId(), { ...card, columnId });
        change((prev) => withCard(prev, card.id, { version }));
      } catch (err) {
        showSaveError(err);
      }
    });
  };

  const editCard = (cardId: string, edit: CardEdit): Promise<EditOutcome> => {
    const { title, details } = latest.current.cards[cardId];
    const changes = edit.details === "" ? { ...edit, details: t("board.noDetails") } : edit;
    change((prev) => withCard(prev, cardId, changes));

    return enqueue(async () => {
      try {
        const saved = await updateCard(boardId(), cardId, changes, latest.current.cards[cardId]?.version ?? 0);
        change((prev) => withCard(prev, cardId, { version: saved.version }));
        return { status: "saved" };
      } catch (err) {
        if (err instanceof ConflictError) {
          const current = err.current as Card;
          change((prev) =>
            withCard(prev, cardId, { title: current.title, details: current.details, version: current.version })
          );
          // The other change may also have moved the card.
          stale.current = true;
          return { status: "conflict", current };
        }
        change((prev) => withCard(prev, cardId, { title, details }));
        showSaveError(err);
        return { status: "failed" };
      }
    });
  };

  /** Called on every keystroke. Keystrokes made while a request is under way are sent together after it. */
  const renameColumn = (columnId: string, title: string) => {
    const before = latest.current.columns.find((c) => c.id === columnId);
    if (!before) return;
    savedTitles.current[columnId] ??= before.title;
    change((prev) => withColumn(prev, columnId, { title }));

    void enqueue(async () => {
      const column = latest.current.columns.find((c) => c.id === columnId);
      if (!column || column.title === savedTitles.current[columnId]) return;
      const sent = column.title;
      try {
        const saved = await updateColumn(boardId(), columnId, { title: sent }, column.version ?? 0);
        savedTitles.current[columnId] = saved.title;
        change((prev) => withColumn(prev, columnId, { version: saved.version }));
      } catch (err) {
        if (err instanceof ConflictError) {
          const current = err.current as Column;
          const draft = latest.current.columns.find((c) => c.id === columnId)?.title ?? sent;
          setError(t("board.columnChangedElsewhere", { title: current.title, draft }));
          savedTitles.current[columnId] = current.title;
          change((prev) => withColumn(prev, columnId, { title: current.title, version: current.version }));
          stale.current = true;
        } else {
          showSaveError(err);
          // Do not send it again for the keystrokes that are already waiting.
          savedTitles.current[columnId] = sent;
        }
      }
    });
  };

  const resetBoard = async () => {
    setResetting(true);
    try {
      await enqueue(() => resetKanbanBoard(locale));
      setError(null);
      await refresh();
    } catch (err) {
      console.error("Failed to reset board:", err);
      setError(t("board.resetFailed"));
    } finally {
      setResetting(false);
    }
  };

  return {
    board, loading, error, setError, resetting,
    refresh, resetBoard, moveCard, renameColumn, addCard, deleteCard, editCard,
  };
}
