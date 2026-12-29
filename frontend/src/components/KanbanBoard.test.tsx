import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { KanbanBoard } from "@/components/KanbanBoard";
import { initialData, type BoardData } from "@/lib/kanban";
import { fakeBoardApi } from "@/test/fakeBoardApi";
import { CARD_DETAILS_MAX, CARD_TITLE_MAX, COLUMN_TITLE_MAX, MAX_CARDS } from "@/lib/limits";

const getFirstColumn = () => screen.getAllByTestId(/column-/i)[0];

describe("KanbanBoard", () => {
  let server: ReturnType<typeof fakeBoardApi>;

  beforeEach(() => {
    vi.restoreAllMocks();
    server = fakeBoardApi();
  });

  it("renders five columns after loading board data", async () => {
    render(<KanbanBoard />);
    expect(await screen.findAllByTestId(/column-/i)).toHaveLength(5);
    expect(server.requests.map((r) => r.path)).toEqual(["/api/boards", "/api/boards/7"]);
  });

  it("renames a column and persists changes to API", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const column = getFirstColumn();
    const input = within(column).getByLabelText("Column title");
    await userEvent.clear(input);
    await userEvent.type(input, "New Name");
    expect(input).toHaveValue("New Name");

    await waitFor(() => expect(server.board.columns[0].title).toBe("New Name"));
    expect(server.changes().every((r) => r.path === "/api/boards/7/columns/col-backlog")).toBe(true);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("never saves a blank column title and restores the old one on blur", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const column = getFirstColumn();
    const input = within(column).getByLabelText("Column title");
    const original = (input as HTMLInputElement).value;

    await userEvent.clear(input);
    await userEvent.type(input, "   ");
    expect(input).toHaveAttribute("aria-invalid", "true");
    expect(within(column).getByRole("alert")).toHaveTextContent(/column title can.t be empty/i);
    expect(server.changes()).toEqual([]);

    await userEvent.tab();
    expect(input).toHaveValue(original);
    expect(input).not.toHaveAttribute("aria-invalid");
    expect(within(column).queryByRole("alert")).not.toBeInTheDocument();
  });

  it("adds and removes a card and persists changes to API", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const column = getFirstColumn();
    const addButton = within(column).getByRole("button", {
      name: /add a card/i,
    });
    await userEvent.click(addButton);

    const titleInput = within(column).getByPlaceholderText(/card title/i);
    await userEvent.type(titleInput, "New card");
    const detailsInput = within(column).getByPlaceholderText(/details/i);
    await userEvent.type(detailsInput, "Notes");

    await userEvent.click(within(column).getByRole("button", { name: /add card/i }));

    expect(within(column).getByText("New card")).toBeInTheDocument();
    await waitFor(() => expect(Object.keys(server.board.cards)).toHaveLength(9));
    const created = server.board.columns[0].cardIds[2];
    expect(server.board.cards[created]).toMatchObject({ title: "New card", details: "Notes" });

    const deleteButton = within(column).getByRole("button", {
      name: /delete new card/i,
    });
    await userEvent.click(deleteButton);

    expect(within(column).queryByText("New card")).not.toBeInTheDocument();
    await waitFor(() => expect(server.board.cards[created]).toBeUndefined());
    expect(server.changes()).toHaveLength(2);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("edits a card and persists changes to API", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const card = screen.getByTestId("card-card-1");
    await userEvent.click(
      within(card).getByRole("button", { name: /edit align roadmap themes/i })
    );

    const titleInput = within(card).getByLabelText("Edit card title");
    await userEvent.clear(titleInput);
    await userEvent.type(titleInput, "Updated title");
    const detailsInput = within(card).getByLabelText("Edit card details");
    await userEvent.clear(detailsInput);
    await userEvent.type(detailsInput, "Updated details");
    await userEvent.click(within(card).getByRole("button", { name: /save/i }));

    expect(within(card).getByText("Updated title")).toBeInTheDocument();
    expect(within(card).getByText("Updated details")).toBeInTheDocument();
    expect(screen.queryByText("Align roadmap themes")).not.toBeInTheDocument();

    await waitFor(() =>
      expect(server.board.cards["card-1"]).toMatchObject({ title: "Updated title", details: "Updated details" })
    );
    expect(server.changes()).toHaveLength(1);
  });

  it("cancels editing a card without changes", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const card = screen.getByTestId("card-card-1");
    await userEvent.click(
      within(card).getByRole("button", { name: /edit align roadmap themes/i })
    );
    const titleInput = within(card).getByLabelText("Edit card title");
    await userEvent.clear(titleInput);
    await userEvent.type(titleInput, "Discarded");
    await userEvent.click(within(card).getByRole("button", { name: /cancel/i }));

    expect(within(card).getByText("Align roadmap themes")).toBeInTheDocument();
    expect(screen.queryByText("Discarded")).not.toBeInTheDocument();
    expect(server.changes()).toEqual([]);
  });

  it("sends nothing when a card is saved without changes", async () => {
    render(<KanbanBoard />);
    await openEditor("card-1");
    await userEvent.click(within(cardElement("card-1")).getByRole("button", { name: /save/i }));

    expect(within(cardElement("card-1")).getByText("Align roadmap themes")).toBeInTheDocument();
    expect(server.changes()).toEqual([]);
  });
});

const cardElement = (id: string) => screen.getByTestId(`card-${id}`);

/** Opens a card's edit form and returns its fields. */
const openEditor = async (id: string) => {
  await screen.findAllByTestId(/column-/i);
  await userEvent.click(within(cardElement(id)).getByRole("button", { name: /^edit /i }));
  return {
    title: within(cardElement(id)).getByLabelText("Edit card title"),
    details: within(cardElement(id)).getByLabelText("Edit card details"),
  };
};

const retype = async (field: HTMLElement, text: string) => {
  await userEvent.clear(field);
  await userEvent.type(field, text);
};

const save = (id: string) =>
  userEvent.click(within(cardElement(id)).getByRole("button", { name: /^save$/i }));

describe("KanbanBoard changes made elsewhere", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("keeps the user's text when the card was changed elsewhere, and saves it the second time", async () => {
    const server = fakeBoardApi();
    render(<KanbanBoard />);
    const fields = await openEditor("card-1");
    await retype(fields.title, "My title");
    server.changeCardElsewhere("card-1", { title: "Their title", details: "Their details" });
    await save("card-1");

    const card = cardElement("card-1");
    expect(await within(card).findByRole("alert")).toHaveTextContent(/changed somewhere else.*Their title.*Their details/i);
    expect(within(card).getByLabelText("Edit card title")).toHaveValue("My title");
    // The user left the details alone, so saving again must not bring the old ones back.
    expect(within(card).getByLabelText("Edit card details")).toHaveValue("Their details");
    expect(server.board.cards["card-1"].title).toBe("Their title");

    await save("card-1");
    await waitFor(() =>
      expect(server.board.cards["card-1"]).toMatchObject({ title: "My title", details: "Their details" })
    );
    expect(await within(card).findByText("My title")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("does not silently replace a change that a reload brought in while the form was open", async () => {
    const server = fakeBoardApi();
    render(<KanbanBoard />);
    const fields = await openEditor("card-1");
    await retype(fields.details, "My details");
    server.changeCardElsewhere("card-1", { title: "Their title" });
    // Deleting a card that changed elsewhere reloads the board.
    server.changeCardElsewhere("card-3", { title: "Also changed" });
    await userEvent.click(within(cardElement("card-3")).getByRole("button", { name: /^delete /i }));
    expect(await screen.findByText("Also changed")).toBeInTheDocument();

    await save("card-1");

    expect(within(cardElement("card-1")).getByRole("alert")).toHaveTextContent("Their title");
    expect(within(cardElement("card-1")).getByLabelText("Edit card title")).toHaveValue("Their title");
    expect(within(cardElement("card-1")).getByLabelText("Edit card details")).toHaveValue("My details");
    expect(server.board.cards["card-1"].details).toBe(initialData.cards["card-1"].details);
  });

  it("brings back a card whose delete was refused, and says why", async () => {
    const server = fakeBoardApi();
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    server.changeCardElsewhere("card-1", { title: "Still needed" });

    await userEvent.click(within(cardElement("card-1")).getByRole("button", { name: /^delete /i }));

    expect(await screen.findByRole("alert")).toHaveTextContent("“Still needed” was changed somewhere else");
    expect(await within(cardElement("card-1")).findByText("Still needed")).toBeInTheDocument();
    expect(server.board.cards["card-1"]).toBeDefined();
  });

  it("shows the other name and the user's when a column was renamed elsewhere", async () => {
    const server = fakeBoardApi();
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    server.changeColumnElsewhere("col-backlog", "Theirs");

    const input = within(getFirstColumn()).getByLabelText("Column title");
    await userEvent.type(input, "!");

    expect(await screen.findByRole("alert")).toHaveTextContent(/renamed to “Theirs”.*“Backlog!” was not saved/);
    expect(input).toHaveValue("Theirs");
    // Renaming still works afterwards, even back to a name used before.
    await retype(input, "Backlog");
    await waitFor(() => expect(server.board.columns[0].title).toBe("Backlog"));
  });

  it("does not conflict with itself: quick changes to one card go out in order", async () => {
    let release = () => {};
    const gate = new Promise<void>((resolve) => (release = resolve));
    let held = false;
    const server = fakeBoardApi(initialData, (request) => {
      if (request.method !== "PATCH" || held) return undefined;
      held = true;
      return gate as unknown as Promise<Response>;
    });
    render(<KanbanBoard />);
    await retype((await openEditor("card-1")).title, "First");
    await save("card-1");
    await retype((await openEditor("card-1")).title, "Second");
    await save("card-1");
    await userEvent.click(within(cardElement("card-1")).getByRole("button", { name: /^delete /i }));
    expect(server.changes()).toHaveLength(1);

    await act(async () => release());

    await waitFor(() => expect(server.board.cards["card-1"]).toBeUndefined());
    expect(server.changes().map((r) => [r.method, r.body?.title])).toEqual([
      ["PATCH", "First"],
      ["PATCH", "Second"],
      ["DELETE", undefined],
    ]);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("opens the form again with the user's text when a save fails", async () => {
    fakeBoardApi(initialData, (request) =>
      request.method === "PATCH"
        ? ({ ok: false, status: 500, json: async () => ({}) } as Response)
        : undefined
    );
    render(<KanbanBoard />);
    await retype((await openEditor("card-1")).title, "Do not lose this");
    await save("card-1");

    expect(await screen.findByRole("alert")).toHaveTextContent("Failed to save changes to the server.");
    expect(within(cardElement("card-1")).getByLabelText("Edit card title")).toHaveValue("Do not lose this");
  });
});

describe("KanbanBoard reset", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  const emptyBoard = {
    ...initialData,
    cards: {},
    columns: initialData.columns.map((c) => ({ ...c, cardIds: [] })),
  };

  const mockApi = () => {
    const server = fakeBoardApi(emptyBoard, (request) => {
      if (request.path === "/api/kanban/reset") {
        Object.assign(server.board, structuredClone(initialData));
      }
      return undefined;
    });
    return server;
  };

  it("restores the sample board after confirmation", async () => {
    mockApi();
    vi.spyOn(window, "confirm").mockReturnValue(true);
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    expect(screen.queryByText("Align roadmap themes")).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: /reset to sample/i }));

    expect(await screen.findByText("Align roadmap themes")).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/kanban/reset",
      expect.objectContaining({ method: "POST" })
    );
  });

  it("does nothing when the confirmation is cancelled", async () => {
    mockApi();
    vi.spyOn(window, "confirm").mockReturnValue(false);
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);

    await userEvent.click(screen.getByRole("button", { name: /reset to sample/i }));

    expect(global.fetch).not.toHaveBeenCalledWith("/api/kanban/reset", expect.anything());
  });
});

describe("KanbanBoard limits", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("limits the new card fields and shows their counters", async () => {
    fakeBoardApi();
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const column = getFirstColumn();
    await userEvent.click(within(column).getByRole("button", { name: /add a card/i }));

    const title = within(column).getByPlaceholderText(/card title/i);
    const details = within(column).getByPlaceholderText(/details/i);
    expect(title).toHaveAttribute("maxLength", String(CARD_TITLE_MAX));
    expect(details).toHaveAttribute("maxLength", String(CARD_DETAILS_MAX));

    await userEvent.type(title, "Hello");
    expect(within(column).getByText(`5 / ${CARD_TITLE_MAX}`)).toBeInTheDocument();
    expect(within(column).getByText(`0 / ${CARD_DETAILS_MAX}`)).toBeInTheDocument();
  });

  it("limits the edited card fields and the column title", async () => {
    fakeBoardApi();
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);

    expect(within(getFirstColumn()).getByLabelText("Column title")).toHaveAttribute(
      "maxLength",
      String(COLUMN_TITLE_MAX)
    );

    const card = screen.getByTestId("card-card-1");
    await userEvent.click(
      within(card).getByRole("button", { name: /edit align roadmap themes/i })
    );
    expect(within(card).getByLabelText("Edit card title")).toHaveAttribute(
      "maxLength",
      String(CARD_TITLE_MAX)
    );
    expect(within(card).getByLabelText("Edit card details")).toHaveAttribute(
      "maxLength",
      String(CARD_DETAILS_MAX)
    );
    expect(
      within(card).getByText(`${"Align roadmap themes".length} / ${CARD_TITLE_MAX}`)
    ).toBeInTheDocument();
  });

  it("blocks adding a card when the board is full", async () => {
    const cards = Object.fromEntries(
      Array.from({ length: MAX_CARDS }, (_, i) => [
        `card-${i}`,
        { id: `card-${i}`, title: `Card ${i}`, details: "" },
      ])
    );
    const fullBoard: BoardData = {
      columns: [
        { id: "col-a", title: "A", cardIds: Object.keys(cards) },
        { id: "col-b", title: "B", cardIds: [] },
      ],
      cards,
    };
    fakeBoardApi(fullBoard);
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);

    expect(screen.queryByRole("button", { name: /add a card/i })).not.toBeInTheDocument();
    expect(screen.getAllByText(`Card limit reached (${MAX_CARDS} max)`)).toHaveLength(2);
  });

  it("shows the server's reason when a save is rejected", async () => {
    fakeBoardApi(initialData, (request) =>
      request.method === "DELETE"
        ? ({ ok: false, status: 422, json: async () => ({ detail: "A board can have at most 200 cards." }) } as Response)
        : undefined
    );
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);

    await userEvent.click(
      within(screen.getByTestId("card-card-1")).getByRole("button", {
        name: /delete align roadmap themes/i,
      })
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Failed to save changes to the server. A board can have at most 200 cards."
    );
  });
});
