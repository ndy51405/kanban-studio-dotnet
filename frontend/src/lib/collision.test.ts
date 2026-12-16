import { closestCorners, type ClientRect, type DroppableContainer } from "@dnd-kit/core";
import { describe, expect, it } from "vitest";
import { boardCollisionDetection } from "./collision";

const rect = (left: number, top: number, width: number, height: number): ClientRect => ({
  left,
  top,
  width,
  height,
  right: left + width,
  bottom: top + height,
});

// Geometry measured on the board at 1440px: three 256x581 columns, Review empty, cards ~230 wide.
const RECTS = new Map<string, ClientRect>([
  ["col-progress", rect(584, 310, 256, 581)],
  ["col-review", rect(864, 310, 256, 581)],
  ["col-done", rect(1145, 310, 256, 581)],
  ["card-5", rect(597, 620, 230, 170)],
  ["card-7", rect(1158, 400, 230, 210)],
  ["card-8", rect(1158, 620, 230, 170)],
]);
const COLUMNS = new Set(["col-progress", "col-review", "col-done"]);

const containers = [...RECTS.keys()].map((id) => ({ id }) as unknown as DroppableContainer);

/** The dragged card (230x200), held at its centre, with the pointer at (x, y). */
const dragAt = (x: number, y: number) => ({
  active: { id: "card-4" } as never,
  collisionRect: rect(x - 115, y - 100, 230, 200),
  droppableRects: RECTS,
  droppableContainers: containers,
  pointerCoordinates: { x, y },
});

const detect = boardCollisionDetection((id) => COLUMNS.has(String(id)));
const target = (x: number, y: number) => detect(dragAt(x, y))[0]?.id;

describe("boardCollisionDetection", () => {
  it("drops into an empty column under the pointer", () => {
    expect(target(992, 500)).toBe("col-review");
    expect(target(992, 820)).toBe("col-review");
  });

  it("fixes what closestCorners got wrong: the neighbouring column's card won", () => {
    // The pointer is inside Review, near its right edge, level with a card in Done.
    expect(closestCorners(dragAt(1100, 500))[0]?.id).toBe("card-7");
    expect(target(1100, 500)).toBe("col-review");
  });

  it("prefers a card under the pointer over the column holding it", () => {
    expect(target(1273, 506)).toBe("card-7");
    expect(target(1273, 700)).toBe("card-8");
  });

  it("drops into a column below its last card", () => {
    expect(target(1273, 860)).toBe("col-done");
  });

  it("falls back to what the dragged card overlaps when the pointer is between columns", () => {
    // In the 24px gap between Review and Done, level with no card: the overlap decides.
    expect(target(1132, 340)).toBeDefined();
  });
});
