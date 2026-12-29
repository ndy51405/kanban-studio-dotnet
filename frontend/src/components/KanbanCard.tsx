import { useId, useState, type FormEvent } from "react";
import { useSortable } from "@dnd-kit/sortable";
import { CSS } from "@dnd-kit/utilities";
import clsx from "clsx";
import type { Card } from "@/lib/kanban";
import type { CardEdit, EditOutcome } from "@/lib/useBoard";
import { CharCounter } from "@/components/CharCounter";
import { CARD_DETAILS_MAX, CARD_TITLE_MAX } from "@/lib/limits";
import { useT } from "@/preferences/PreferencesProvider";

type KanbanCardProps = {
  card: Card;
  onDelete: (cardId: string) => void;
  /** Saves the changes; the card shows them until the outcome is known. */
  onEdit: (cardId: string, changes: CardEdit) => Promise<EditOutcome>;
};

export const KanbanCard = ({ card, onDelete, onEdit }: KanbanCardProps) => {
  const t = useT();
  const [isEditing, setIsEditing] = useState(false);
  const [title, setTitle] = useState(card.title);
  const [details, setDetails] = useState(card.details);
  // The card's text that the draft started from, to tell what the user changed and what changed elsewhere.
  const [base, setBase] = useState({ title: card.title, details: card.details });
  // The card's latest text, when someone else changed it while the user was editing.
  const [conflict, setConflict] = useState<{ title: string; details: string } | null>(null);
  const titleCounterId = useId();
  const detailsCounterId = useId();

  const { attributes, listeners, setNodeRef, transform, transition, isDragging } =
    useSortable({ id: card.id, disabled: isEditing });

  const style = {
    transform: CSS.Transform.toString(transform),
    transition,
  };

  const startEditing = () => {
    setTitle(card.title);
    setDetails(card.details);
    setBase({ title: card.title, details: card.details });
    setConflict(null);
    setIsEditing(true);
  };

  /** Keeps what the user typed, takes the latest text for a field they left alone, and shows what it now replaces. */
  const showConflict = (latest: { title: string; details: string }) => {
    if (title.trim() === base.title) setTitle(latest.title);
    if (details.trim() === base.details) setDetails(latest.details);
    setBase({ title: latest.title, details: latest.details });
    setConflict({ title: latest.title, details: latest.details });
    setIsEditing(true);
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!title.trim()) {
      return;
    }
    if (card.title !== base.title || card.details !== base.details) {
      // The board was reloaded with someone else's change while this form was open.
      showConflict(card);
      return;
    }

    const changes: CardEdit = {};
    if (title.trim() !== base.title) changes.title = title.trim();
    if (details.trim() !== base.details) changes.details = details.trim();
    setIsEditing(false);
    setConflict(null);
    if (Object.keys(changes).length === 0) {
      return;
    }

    const outcome = await onEdit(card.id, changes);
    if (outcome.status === "conflict") {
      showConflict(outcome.current);
    } else if (outcome.status === "failed") {
      setIsEditing(true);
    }
  };

  return (
    <article
      ref={setNodeRef}
      style={style}
      className={clsx(
        "card group rounded-(--radius-card) border border-transparent bg-(--card) px-4 py-4 shadow-(--shadow-card)",
        "transition-all duration-200",
        "hover:-translate-y-0.5 hover:border-(--line) hover:shadow-(--shadow-card-hover)",
        isDragging && "opacity-60 shadow-(--shadow-pop) hover:translate-y-0"
      )}
      {...(isEditing ? {} : attributes)}
      {...(isEditing ? {} : listeners)}
      data-testid={`card-${card.id}`}
    >
      {isEditing ? (
        <form onSubmit={handleSubmit} className="space-y-3">
          {conflict ? (
            <div
              role="alert"
              className="rounded-(--radius-small) border border-(--danger-line) bg-(--danger-bg) px-3 py-2 text-xs leading-5 text-(--danger-ink)"
            >
              <p>{t("card.conflict")}</p>
              <p className="mt-1 font-semibold break-words">{conflict.title}</p>
              <p className="break-words">{conflict.details}</p>
            </div>
          ) : null}
          <div className="space-y-1">
            <input
              value={title}
              onChange={(event) => setTitle(event.target.value)}
              aria-label={t("card.titleLabel")}
              aria-describedby={titleCounterId}
              maxLength={CARD_TITLE_MAX}
              className="w-full rounded-(--radius-small) border border-(--line) bg-(--card) px-3 py-2 text-sm font-medium text-(--ink) outline-none transition focus:border-(--link)"
              required
            />
            <CharCounter id={titleCounterId} length={title.length} max={CARD_TITLE_MAX} />
          </div>
          <div className="space-y-1">
            <textarea
              value={details}
              onChange={(event) => setDetails(event.target.value)}
              aria-label={t("card.detailsLabel")}
              aria-describedby={detailsCounterId}
              maxLength={CARD_DETAILS_MAX}
              rows={3}
              className="w-full resize-none rounded-(--radius-small) border border-(--line) bg-(--card) px-3 py-2 text-sm text-(--ink-muted) outline-none transition focus:border-(--link)"
            />
            <CharCounter
              id={detailsCounterId}
              length={details.length}
              max={CARD_DETAILS_MAX}
            />
          </div>
          <div className="flex items-center gap-2">
            <button
              type="submit"
              className="rounded-full bg-(--accent) px-4 py-2 text-xs font-semibold uppercase tracking-wide text-(--accent-ink) transition hover:brightness-110"
            >
              {t("card.save")}
            </button>
            <button
              type="button"
              onClick={() => setIsEditing(false)}
              className="rounded-full border border-(--line) px-3 py-2 text-xs font-semibold uppercase tracking-wide text-(--ink-muted) transition hover:text-(--ink)"
            >
              {t("card.cancel")}
            </button>
          </div>
        </form>
      ) : (
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0 flex-1">
            <h4 className="font-display text-base font-semibold text-(--ink)">
              {card.title}
            </h4>
            <p className="mt-2 text-sm leading-6 text-(--ink-muted)">
              {card.details}
            </p>
          </div>
          <div className="card-actions flex shrink-0 items-center gap-1 opacity-0 transition-opacity duration-200 group-hover:opacity-100 group-focus-within:opacity-100">
            <button
              type="button"
              onClick={startEditing}
              className="rounded-lg p-1.5 text-(--link) transition hover:bg-(--field)"
              aria-label={t("card.editLabel", { title: card.title })}
              title={t("card.edit")}
            >
              <svg
                xmlns="http://www.w3.org/2000/svg"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
                className="h-4 w-4"
                aria-hidden="true"
              >
                <path d="M17 3a2.85 2.83 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5Z" />
                <path d="m15 5 4 4" />
              </svg>
            </button>
            <button
              type="button"
              onClick={() => onDelete(card.id)}
              className="rounded-lg p-1.5 text-(--ink-muted) transition hover:bg-(--field) hover:text-(--ink)"
              aria-label={t("card.deleteLabel", { title: card.title })}
              title={t("card.remove")}
            >
              <svg
                xmlns="http://www.w3.org/2000/svg"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
                className="h-4 w-4"
                aria-hidden="true"
              >
                <path d="M3 6h18" />
                <path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6" />
                <path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2" />
                <line x1="10" x2="10" y1="11" y2="17" />
                <line x1="14" x2="14" y1="11" y2="17" />
              </svg>
            </button>
          </div>
        </div>
      )}
    </article>
  );
};
