import { useEffect, useMemo, useState } from "react";
import {
  DndContext,
  DragOverlay,
  PointerSensor,
  useSensor,
  useSensors,
  type DragEndEvent,
  type DragStartEvent,
} from "@dnd-kit/core";
import { KanbanColumn } from "@/components/KanbanColumn";
import { KanbanCardPreview } from "@/components/KanbanCardPreview";
import { ChatSidebar } from "@/components/ChatSidebar";
import { boardCollisionDetection } from "@/lib/collision";
import { createId, initialData, moveCard, type BoardData } from "@/lib/kanban";
import { fetchKanbanBoard, resetKanbanBoard, updateKanbanBoard } from "@/lib/api";
import { MAX_CARDS } from "@/lib/limits";
import { usePreferences } from "@/preferences/PreferencesProvider";

export interface KanbanBoardProps {
  user?: string;
  initialBoard?: BoardData;
}

export const KanbanBoard = ({ user: _user, initialBoard }: KanbanBoardProps = {}) => {
  const { locale, t } = usePreferences();
  const [board, setBoard] = useState<BoardData>(() => initialBoard || initialData);
  const [loading, setLoading] = useState(!initialBoard);
  const [error, setError] = useState<string | null>(null);
  const [activeCardId, setActiveCardId] = useState<string | null>(null);
  const [isChatOpen, setIsChatOpen] = useState(false);

  useEffect(() => {
    if (initialBoard) {
      return;
    }
    let isMounted = true;
    fetchKanbanBoard()
      .then((data) => {
        if (isMounted) {
          setBoard(data);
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

  const persistBoard = (newBoard: BoardData) => {
    updateKanbanBoard(newBoard).catch((err) => {
      console.error("Failed to persist board:", err);
      // A 422 names the limit that was broken (e.g. a title too long), so show it.
      const reason = err instanceof Error && err.message ? ` ${err.message}` : "";
      setError(`${t("board.saveFailed")}${reason}`);
    });
  };

  const [resetting, setResetting] = useState(false);

  const handleReset = async () => {
    if (!window.confirm(t("board.resetConfirm"))) {
      return;
    }
    setResetting(true);
    try {
      setBoard(await resetKanbanBoard(locale));
      setError(null);
    } catch (err) {
      console.error("Failed to reset board:", err);
      setError(t("board.resetFailed"));
    } finally {
      setResetting(false);
    }
  };

  const sensors = useSensors(
    useSensor(PointerSensor, {
      activationConstraint: { distance: 6 },
    })
  );

  const cardsById = useMemo(() => board.cards, [board.cards]);

  const collisionDetection = useMemo(() => {
    const columnIds = new Set<string | number>(board.columns.map((column) => column.id));
    return boardCollisionDetection((id) => columnIds.has(id));
  }, [board.columns]);

  const handleDragStart = (event: DragStartEvent) => {
    setActiveCardId(event.active.id as string);
  };

  const handleDragEnd = (event: DragEndEvent) => {
    const { active, over } = event;
    setActiveCardId(null);

    if (!over || active.id === over.id) {
      return;
    }

    setBoard((prev) => {
      const updated = {
        ...prev,
        columns: moveCard(prev.columns, active.id as string, over.id as string),
      };
      persistBoard(updated);
      return updated;
    });
  };

  const handleRenameColumn = (columnId: string, title: string) => {
    setBoard((prev) => {
      const updated = {
        ...prev,
        columns: prev.columns.map((column) =>
          column.id === columnId ? { ...column, title } : column
        ),
      };
      persistBoard(updated);
      return updated;
    });
  };

  const cardLimitReached = Object.keys(board.cards).length >= MAX_CARDS;

  const handleAddCard = (columnId: string, title: string, details: string) => {
    if (cardLimitReached) {
      setError(t("board.cardLimit", { max: MAX_CARDS }));
      return;
    }
    const id = createId("card");
    setBoard((prev) => {
      const updated = {
        ...prev,
        cards: {
          ...prev.cards,
          [id]: { id, title, details: details || t("board.noDetails") },
        },
        columns: prev.columns.map((column) =>
          column.id === columnId
            ? { ...column, cardIds: [...column.cardIds, id] }
            : column
        ),
      };
      persistBoard(updated);
      return updated;
    });
  };

  const handleDeleteCard = (columnId: string, cardId: string) => {
    setBoard((prev) => {
      const updated = {
        ...prev,
        cards: Object.fromEntries(
          Object.entries(prev.cards).filter(([id]) => id !== cardId)
        ),
        columns: prev.columns.map((column) =>
          column.id === columnId
            ? {
                ...column,
                cardIds: column.cardIds.filter((id) => id !== cardId),
              }
            : column
        ),
      };
      persistBoard(updated);
      return updated;
    });
  };

  const handleEditCard = (cardId: string, title: string, details: string) => {
    setBoard((prev) => {
      const updated = {
        ...prev,
        cards: {
          ...prev.cards,
          [cardId]: { id: cardId, title, details: details || t("board.noDetails") },
        },
      };
      persistBoard(updated);
      return updated;
    });
  };

  const activeCard = activeCardId ? cardsById[activeCardId] : null;

  if (loading) {
    return (
      <div className="relative z-[1] flex min-h-[calc(100vh-4rem)] items-center justify-center">
        <div className="text-center">
          <h1 className="font-display text-2xl font-semibold text-(--ink)">{t("board.title")}</h1>
          <p className="mt-2 text-xs font-semibold uppercase tracking-[0.25em] text-(--ink-muted)">
            {t("board.loading")}
          </p>
        </div>
      </div>
    );
  }

  const secondaryButtonClass =
    "btn rounded-(--radius-control) border border-(--line) bg-(--card) px-5 py-3 text-xs font-semibold uppercase tracking-[0.2em] text-(--ink) shadow-sm transition hover:bg-(--field) focus:outline-none focus:ring-2 focus:ring-(--focus) disabled:opacity-50";

  return (
    <div className="relative">
      <main className="relative z-[1] mx-auto flex min-h-[calc(100vh-4rem)] max-w-[1500px] flex-col gap-6 px-6 pb-16 pt-6 max-[720px]:gap-4 max-[720px]:px-3.5">
        <header className="panel board-head flex flex-col gap-4 rounded-(--radius-panel) border border-(--line) bg-(--panel) px-8 py-5 shadow-(--shadow-panel) backdrop-blur max-[720px]:px-5 max-[720px]:py-4">
          {error ? (
            <div
              role="alert"
              className="flex items-center justify-between rounded-(--radius-control) border border-(--danger-line) bg-(--danger-bg) px-4 py-3 text-xs font-medium text-(--danger-ink)"
            >
              <span>{error}</span>
              <button
                type="button"
                onClick={() => setError(null)}
                className="ml-4 font-bold text-(--danger-ink) hover:opacity-70"
              >
                {t("board.dismiss")}
              </button>
            </div>
          ) : null}

          <div className="flex flex-wrap items-center justify-between gap-4">
            <div>
              <h1 className="font-display text-3xl font-semibold text-(--ink) max-[720px]:text-2xl">
                {t("board.title")}
              </h1>
              <p className="mt-1 max-w-xl text-sm leading-6 text-(--ink-muted)">{t("board.description")}</p>
            </div>
            <div className="flex flex-col items-start gap-3 sm:flex-row sm:items-center">
              <button
                type="button"
                onClick={() => setIsChatOpen((prev) => !prev)}
                aria-expanded={isChatOpen}
                className={`${secondaryButtonClass} flex items-center gap-2`}
              >
                <span className="dot h-2 w-2 rounded-full bg-(--marker)" aria-hidden="true" />
                {t("board.aiAssistant")}
              </button>
              <button type="button" onClick={handleReset} disabled={resetting} className={secondaryButtonClass}>
                {resetting ? t("board.resetting") : t("board.reset")}
              </button>
            </div>
          </div>
        </header>

        <DndContext
          sensors={sensors}
          collisionDetection={collisionDetection}
          onDragStart={handleDragStart}
          onDragEnd={handleDragEnd}
        >
          <section className="grid gap-6 lg:grid-cols-5">
            {board.columns.map((column) => (
              <KanbanColumn
                key={column.id}
                column={column}
                cards={column.cardIds.map((cardId) => board.cards[cardId])}
                onRename={handleRenameColumn}
                onAddCard={handleAddCard}
                onDeleteCard={handleDeleteCard}
                onEditCard={handleEditCard}
                cardLimitReached={cardLimitReached}
              />
            ))}
          </section>
          <DragOverlay>
            {activeCard ? (
              <div className="w-[260px]">
                <KanbanCardPreview card={activeCard} />
              </div>
            ) : null}
          </DragOverlay>
        </DndContext>
      </main>

      <ChatSidebar
        isOpen={isChatOpen}
        onClose={() => setIsChatOpen(false)}
        onBoardUpdate={(newBoard) => setBoard(newBoard)}
      />
    </div>
  );
};
