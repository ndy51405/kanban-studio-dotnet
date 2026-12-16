import clsx from "clsx";

type CharCounterProps = {
  length: number;
  max: number;
  id?: string;
  className?: string;
  /** "column" when it sits straight on a column rather than on a card or panel. */
  surface?: "panel" | "column";
};

/** "n / max" under a text field: amber from 90% of the limit, red at the limit. */
export const CharCounter = ({ length, max, id, className, surface = "panel" }: CharCounterProps) => (
  <p
    id={id}
    className={clsx(
      "text-right text-[10px] font-semibold uppercase tracking-wider tabular-nums",
      length >= max
        ? "text-(--danger-ink)"
        : length >= max * 0.9
          ? "text-amber-600"
          : surface === "column"
            ? "text-(--on-column-muted)"
            : "text-(--ink-muted)",
      className
    )}
  >
    {length} / {max}
  </p>
);
