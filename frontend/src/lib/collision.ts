import {
  closestCenter,
  pointerWithin,
  rectIntersection,
  type CollisionDetection,
  type UniqueIdentifier,
} from "@dnd-kit/core";

/**
 * Picks the drop target for a card on the board, where cards are droppables inside column droppables.
 *
 * What is under the pointer decides, falling back to what the dragged card overlaps. Among those, a card wins
 * over the column that holds it (dropping between cards inserts there); with no card hit, the column itself
 * is the target, so an empty column, or the space below a column's last card, takes the drop.
 *
 * Corner distance alone (closestCorners) gets empty columns wrong: their corners are far apart, so a card in
 * the neighbouring column is often "closer" than the empty column the pointer is actually in.
 */
export const boardCollisionDetection =
  (isColumnId: (id: UniqueIdentifier) => boolean): CollisionDetection =>
  (args) => {
    const underPointer = pointerWithin(args);
    const hits = underPointer.length > 0 ? underPointer : rectIntersection(args);

    const cardIds = new Set(hits.filter((hit) => !isColumnId(hit.id)).map((hit) => hit.id));
    if (cardIds.size === 0) {
      return hits;
    }
    return closestCenter({
      ...args,
      droppableContainers: args.droppableContainers.filter((container) => cardIds.has(container.id)),
    });
  };
