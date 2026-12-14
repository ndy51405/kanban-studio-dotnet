import clsx from "clsx";

type CharCounterProps = {
  length: number;
  max: number;
  id?: string;
  className?: string;
};

/** "n / max" under a text field: amber from 90% of the limit, red at the limit. */
export const CharCounter = ({ length, max, id, className }: CharCounterProps) => (
  <p
    id={id}
    className={clsx(
      "text-right text-[10px] font-semibold uppercase tracking-wider tabular-nums",
      length >= max
        ? "text-red-600"
        : length >= max * 0.9
          ? "text-amber-600"
          : "text-[var(--gray-text)]",
      className
    )}
  >
    {length} / {max}
  </p>
);
