import { useId, useState } from "react";
import clsx from "clsx";
import { useDroppable } from "@dnd-kit/core";
import { SortableContext, verticalListSortingStrategy } from "@dnd-kit/sortable";
import type { Card, Column } from "@/lib/kanban";
import type { CardEdit, EditOutcome } from "@/lib/useBoard";
import { KanbanCard } from "@/components/KanbanCard";
import { NewCardForm } from "@/components/NewCardForm";
import { CharCounter } from "@/components/CharCounter";
import { COLUMN_TITLE_MAX } from "@/lib/limits";
import { useT } from "@/preferences/PreferencesProvider";

type KanbanColumnProps = {
  column: Column;
  cards: Card[];
  onRename: (columnId: string, title: string) => void;
  onAddCard: (columnId: string, title: string, details: string) => void;
  onDeleteCard: (cardId: string) => void;
  onEditCard: (cardId: string, changes: CardEdit) => Promise<EditOutcome>;
  /** True when the board already holds the most cards it may: adding is blocked. */
  cardLimitReached?: boolean;
};

export const KanbanColumn = ({
  column,
  cards,
  onRename,
  onAddCard,
  onDeleteCard,
  onEditCard,
  cardLimitReached = false,
}: KanbanColumnProps) => {
  const t = useT();
  const { setNodeRef, isOver } = useDroppable({ id: column.id });
  const titleCounterId = useId();
  const titleErrorId = useId();

  // The field keeps its own draft so it can sit empty while the user retypes a name.
  // A blank title is never sent to the board (the server rejects it); leaving the
  // field while it is blank puts the last saved name back.
  const [draftTitle, setDraftTitle] = useState(column.title);
  const [syncedTitle, setSyncedTitle] = useState(column.title);
  if (column.title !== syncedTitle) {
    // The title changed from outside (AI assistant, reset): show the new name.
    setSyncedTitle(column.title);
    setDraftTitle(column.title);
  }
  const titleBlank = draftTitle.trim() === "";

  const handleTitleChange = (value: string) => {
    setDraftTitle(value);
    if (value.trim() !== "") onRename(column.id, value);
  };

  return (
    <section
      ref={setNodeRef}
      className={clsx(
        "column flex min-h-[520px] flex-col rounded-(--radius-column) border border-(--column-line) bg-(--column) p-4 shadow-(--shadow-panel) transition",
        isOver && "ring-2 ring-(--marker)"
      )}
      data-testid={`column-${column.id}`}
    >
      <div className="flex items-start justify-between gap-3">
        <div className="group/title w-full">
          <div className="flex items-center gap-3">
            <div className="col-marker h-2 w-10 rounded-full bg-(--marker)" aria-hidden="true" />
            <span className="text-xs font-semibold uppercase tracking-[0.2em] text-(--on-column-muted)">
              {t("column.cardCount", { count: cards.length })}
            </span>
          </div>
          <input
            value={draftTitle}
            onChange={(event) => handleTitleChange(event.target.value)}
            onBlur={() => {
              if (titleBlank) setDraftTitle(column.title);
            }}
            maxLength={COLUMN_TITLE_MAX}
            aria-invalid={titleBlank || undefined}
            aria-describedby={titleBlank ? `${titleErrorId} ${titleCounterId}` : titleCounterId}
            className="mt-3 w-full bg-transparent font-display text-lg font-semibold text-(--on-column) outline-none"
            aria-label={t("column.titleLabel")}
          />
          {titleBlank ? (
            <p id={titleErrorId} role="alert" className="mt-1 text-xs font-medium text-(--danger-ink)">
              {t("column.titleRequired")}
            </p>
          ) : null}
          {/* Only visible while the title is being edited, to keep the header quiet otherwise. */}
          <CharCounter
            id={titleCounterId}
            length={draftTitle.length}
            max={COLUMN_TITLE_MAX}
            surface="column"
            className="opacity-0 transition-opacity group-focus-within/title:opacity-100"
          />
        </div>
      </div>
      <div className="mt-4 flex flex-1 flex-col gap-3">
        <SortableContext items={column.cardIds} strategy={verticalListSortingStrategy}>
          {cards.map((card) => (
            <KanbanCard
              key={card.id}
              card={card}
              onDelete={onDeleteCard}
              onEdit={onEditCard}
            />
          ))}
        </SortableContext>
        {cards.length === 0 && (
          <div className="flex flex-1 items-center justify-center rounded-(--radius-card) border border-dashed border-(--column-line) px-3 py-6 text-center text-xs font-semibold uppercase tracking-[0.2em] text-(--on-column-muted)">
            {t("column.empty")}
          </div>
        )}
      </div>
      <NewCardForm
        onAdd={(title, details) => onAddCard(column.id, title, details)}
        cardLimitReached={cardLimitReached}
      />
    </section>
  );
};
