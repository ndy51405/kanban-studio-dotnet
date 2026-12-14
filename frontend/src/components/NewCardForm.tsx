import { useId, useState, type FormEvent } from "react";
import { CharCounter } from "@/components/CharCounter";
import { CARD_DETAILS_MAX, CARD_TITLE_MAX, MAX_CARDS } from "@/lib/limits";

const initialFormState = { title: "", details: "" };

type NewCardFormProps = {
  onAdd: (title: string, details: string) => void;
  /** True when the board already holds MAX_CARDS cards: adding is blocked. */
  cardLimitReached?: boolean;
};

export const NewCardForm = ({ onAdd, cardLimitReached = false }: NewCardFormProps) => {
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
      <p className="mt-4 rounded-2xl border border-dashed border-[var(--stroke)] px-3 py-2.5 text-center text-[10px] font-semibold uppercase tracking-wider text-[var(--gray-text)]">
        Card limit reached ({MAX_CARDS} max)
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
              placeholder="Card title"
              maxLength={CARD_TITLE_MAX}
              aria-describedby={titleCounterId}
              className="w-full rounded-xl border border-[var(--stroke)] bg-white px-3 py-2 text-sm font-medium text-[var(--navy-dark)] outline-none transition focus:border-[var(--primary-blue)]"
              required
            />
            <CharCounter
              id={titleCounterId}
              length={formState.title.length}
              max={CARD_TITLE_MAX}
            />
          </div>
          <div className="space-y-1">
            <textarea
              value={formState.details}
              onChange={(event) =>
                setFormState((prev) => ({ ...prev, details: event.target.value }))
              }
              placeholder="Details"
              rows={3}
              maxLength={CARD_DETAILS_MAX}
              aria-describedby={detailsCounterId}
              className="w-full resize-none rounded-xl border border-[var(--stroke)] bg-white px-3 py-2 text-sm text-[var(--gray-text)] outline-none transition focus:border-[var(--primary-blue)]"
            />
            <CharCounter
              id={detailsCounterId}
              length={formState.details.length}
              max={CARD_DETAILS_MAX}
            />
          </div>
          {cardLimitReached ? (
            <p role="alert" className="text-xs text-red-700">
              The board already has {MAX_CARDS} cards, the most it can hold.
              Delete a card before adding another.
            </p>
          ) : null}
          <div className="flex items-center gap-2">
            <button
              type="submit"
              disabled={cardLimitReached}
              className="rounded-full bg-[var(--secondary-purple)] px-4 py-2 text-xs font-semibold uppercase tracking-wide text-white transition hover:brightness-110 disabled:opacity-50"
            >
              Add card
            </button>
            <button
              type="button"
              onClick={() => {
                setIsOpen(false);
                setFormState(initialFormState);
              }}
              className="rounded-full border border-[var(--stroke)] px-3 py-2 text-xs font-semibold uppercase tracking-wide text-[var(--gray-text)] transition hover:text-[var(--navy-dark)]"
            >
              Cancel
            </button>
          </div>
        </form>
      ) : (
        <button
          type="button"
          onClick={() => setIsOpen(true)}
          className="group flex w-full items-center justify-center rounded-2xl border border-dashed border-[var(--stroke)] py-2.5 text-xs font-semibold tracking-wider text-[var(--primary-blue)] transition-all duration-300 hover:border-[var(--primary-blue)] hover:bg-[var(--surface)]"
          aria-label="Add a card"
          title="Add a card"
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
          <span className="max-w-0 overflow-hidden whitespace-nowrap opacity-0 transition-all duration-300 ease-out group-hover:ml-2 group-hover:max-w-xs group-hover:opacity-100 group-focus-visible:ml-2 group-focus-visible:max-w-xs group-focus-visible:opacity-100">
            ADD A CARD
          </span>
        </button>
      )}
    </div>
  );
};
