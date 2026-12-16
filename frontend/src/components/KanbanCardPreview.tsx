import type { Card } from "@/lib/kanban";

type KanbanCardPreviewProps = {
  card: Card;
};

export const KanbanCardPreview = ({ card }: KanbanCardPreviewProps) => (
  <article className="card rounded-(--radius-card) border border-transparent bg-(--card) px-4 py-4 shadow-(--shadow-pop)">
    <div className="flex items-start justify-between gap-3">
      <div>
        <h4 className="font-display text-base font-semibold text-(--ink)">
          {card.title}
        </h4>
        <p className="mt-2 text-sm leading-6 text-(--ink-muted)">
          {card.details}
        </p>
      </div>
    </div>
  </article>
);
