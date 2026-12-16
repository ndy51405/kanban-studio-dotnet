import { useId, useState, type FormEvent } from "react";
import { CharCounter } from "@/components/CharCounter";
import { CARD_DETAILS_MAX, CARD_TITLE_MAX, MAX_CARDS } from "@/lib/limits";
import { useT } from "@/preferences/PreferencesProvider";

const initialFormState = { title: "", details: "" };

type NewCardFormProps = {
  onAdd: (title: string, details: string) => void;
  /** True when the board already holds MAX_CARDS cards: adding is blocked. */
  cardLimitReached?: boolean;
};

export const NewCardForm = ({ onAdd, cardLimitReached = false }: NewCardFormProps) => {
  const t = useT();
  const [isOpen, setIsOpen] = useState(false);
  const [formState, setFormState] = useState(initialFormState);
  const titleCounterId = useId();
  const detailsCounterId = useId();

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!formState.title.trim() || cardLimitReached) {
      return;
    }
    onAdd(formState.title.trim(), formState.details.trim());
    setFormState(initialFormState);
    setIsOpen(false);
  };

  if (cardLimitReached && !isOpen) {
    return (
      <p className="mt-4 rounded-(--radius-card) border border-dashed border-(--column-line) px-3 py-2.5 text-center text-[10px] font-semibold uppercase tracking-wider text-(--on-column-muted)">
        {t("newCard.limitReached", { max: MAX_CARDS })}
      </p>
    );
  }

  return (
    <div className="mt-4">
      {isOpen ? (
        <form onSubmit={handleSubmit} className="space-y-3">
          <div className="space-y-1">
            <input
              value={formState.title}
              onChange={(event) =>
                setFormState((prev) => ({ ...prev, title: event.target.value }))
              }
              placeholder={t("newCard.titlePlaceholder")}
              maxLength={CARD_TITLE_MAX}
              aria-describedby={titleCounterId}
              className="w-full rounded-(--radius-small) border border-(--line) bg-(--card) px-3 py-2 text-sm font-medium text-(--ink) outline-none transition focus:border-(--link)"
              required
            />
            <CharCounter
              id={titleCounterId}
              length={formState.title.length}
              max={CARD_TITLE_MAX}
              surface="column"
            />
          </div>
          <div className="space-y-1">
            <textarea
              value={formState.details}
              onChange={(event) =>
                setFormState((prev) => ({ ...prev, details: event.target.value }))
              }
              placeholder={t("newCard.detailsPlaceholder")}
              rows={3}
              maxLength={CARD_DETAILS_MAX}
              aria-describedby={detailsCounterId}
              className="w-full resize-none rounded-(--radius-small) border border-(--line) bg-(--card) px-3 py-2 text-sm text-(--ink-muted) outline-none transition focus:border-(--link)"
            />
            <CharCounter
              id={detailsCounterId}
              length={formState.details.length}
              max={CARD_DETAILS_MAX}
              surface="column"
            />
          </div>
          {cardLimitReached ? (
            <p role="alert" className="text-xs text-(--danger-ink)">
              {t("newCard.limitAlert", { max: MAX_CARDS })}
            </p>
          ) : null}
          <div className="flex items-center gap-2">
            <button
              type="submit"
              disabled={cardLimitReached}
              className="rounded-full bg-(--accent) px-4 py-2 text-xs font-semibold uppercase tracking-wide text-(--accent-ink) transition hover:brightness-110 disabled:opacity-50"
            >
              {t("newCard.add")}
            </button>
            <button
              type="button"
              onClick={() => {
                setIsOpen(false);
                setFormState(initialFormState);
              }}
              className="rounded-full border border-(--column-line) px-3 py-2 text-xs font-semibold uppercase tracking-wide text-(--on-column-muted) transition hover:text-(--on-column)"
            >
              {t("newCard.cancel")}
            </button>
          </div>
        </form>
      ) : (
        <button
          type="button"
          onClick={() => setIsOpen(true)}
          className="add-card group flex w-full items-center justify-center rounded-(--radius-card) border border-dashed border-(--column-line) py-2.5 text-xs font-semibold tracking-wider text-(--column-action) transition-all duration-300 hover:border-(--column-action) hover:bg-[color-mix(in_srgb,var(--column-action)_8%,transparent)]"
          aria-label={t("newCard.open")}
          title={t("newCard.open")}
        >
          <svg
            xmlns="http://www.w3.org/2000/svg"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2.5"
            strokeLinecap="round"
            strokeLinejoin="round"
            className="h-4 w-4 shrink-0"
            aria-hidden="true"
          >
            <line x1="12" y1="5" x2="12" y2="19" />
            <line x1="5" y1="12" x2="19" y2="12" />
          </svg>
          <span className="max-w-0 overflow-hidden whitespace-nowrap opacity-0 transition-all duration-300 ease-out group-hover:ml-2 group-hover:max-w-xs group-hover:opacity-100 group-focus-visible:ml-2 group-focus-visible:max-w-xs group-focus-visible:opacity-100 uppercase">
            {t("newCard.open")}
          </span>
        </button>
      )}
    </div>
  );
};
