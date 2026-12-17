import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { KanbanBoard } from "@/components/KanbanBoard";
import { initialData, type BoardData } from "@/lib/kanban";
import { CARD_DETAILS_MAX, CARD_TITLE_MAX, COLUMN_TITLE_MAX, MAX_CARDS } from "@/lib/limits";

const getFirstColumn = () => screen.getAllByTestId(/column-/i)[0];

describe("KanbanBoard", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(global, "fetch").mockImplementation(async (url, init) => {
      const urlStr = typeof url === "string" ? url : url.toString();
      if (urlStr.includes("/api/kanban")) {
        if (init?.method === "PUT") {
          return {
            ok: true,
            json: async () => JSON.parse(init.body as string),
          } as Response;
        }
        return {
          ok: true,
          json: async () => initialData,
        } as Response;
      }
      return {
        ok: true,
        json: async () => ({}),
      } as Response;
    });
  });

  it("renders five columns after loading board data", async () => {
    render(<KanbanBoard />);
    expect(await screen.findAllByTestId(/column-/i)).toHaveLength(5);
    expect(global.fetch).toHaveBeenCalledWith("/api/kanban", expect.anything());
  });

  it("renames a column and persists changes to API", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const column = getFirstColumn();
    const input = within(column).getByLabelText("Column title");
    await userEvent.clear(input);
    await userEvent.type(input, "New Name");
    expect(input).toHaveValue("New Name");

    expect(global.fetch).toHaveBeenCalledWith(
      "/api/kanban",
      expect.objectContaining({
        method: "PUT",
        body: expect.stringContaining('"title":"New Name"'),
      })
    );
  });

  it("never saves a blank column title and restores the old one on blur", async () => {
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);
    const column = getFirstColumn();
    const input = within(column).getByLabelText("Column title");
    const original = (input as HTMLInputElement).value;
    vi.mocked(global.fetch).mockClear();

    await userEvent.clear(input);
    await userEvent.type(input, "   ");
    expect(input).toHaveAttribute("aria-invalid", "true");
    expect(within(column).getByRole("alert")).toHaveTextContent(/column title can.t be empty/i);
    expect(global.fetch).not.toHaveBeenCalledWith(
      "/api/kanban",
      expect.objectContaining({ method: "PUT" })
    );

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
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/kanban",
      expect.objectContaining({
        method: "PUT",
        body: expect.stringContaining('"title":"New card"'),
      })
    );

    const deleteButton = within(column).getByRole("button", {
      name: /delete new card/i,
    });
    await userEvent.click(deleteButton);

    expect(within(column).queryByText("New card")).not.toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/kanban",
      expect.objectContaining({
        method: "PUT",
      })
    );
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

    expect(global.fetch).toHaveBeenCalledWith(
      "/api/kanban",
      expect.objectContaining({
        method: "PUT",
        body: expect.stringContaining('"title":"Updated title"'),
      })
    );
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

  const mockApi = () =>
    vi.spyOn(global, "fetch").mockImplementation(async (url) => {
      const urlStr = typeof url === "string" ? url : url.toString();
      const body = urlStr.endsWith("/api/kanban/reset") ? initialData : emptyBoard;
      return { ok: true, status: 200, json: async () => body } as Response;
    });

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

  const mockApi = (board: BoardData, putResponse?: { status: number; detail: string }) =>
    vi.spyOn(global, "fetch").mockImplementation(async (_url, init) => {
      if (init?.method === "PUT" && putResponse) {
        return {
          ok: false,
          status: putResponse.status,
          json: async () => ({ detail: putResponse.detail }),
        } as Response;
      }
      return { ok: true, status: 200, json: async () => board } as Response;
    });

  it("limits the new card fields and shows their counters", async () => {
    mockApi(initialData);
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
    mockApi(initialData);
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
    mockApi(fullBoard);
    render(<KanbanBoard />);
    await screen.findAllByTestId(/column-/i);

    expect(screen.queryByRole("button", { name: /add a card/i })).not.toBeInTheDocument();
    expect(screen.getAllByText(`Card limit reached (${MAX_CARDS} max)`)).toHaveLength(2);
  });

  it("shows the server's reason when a save is rejected", async () => {
    mockApi(initialData, { status: 422, detail: "A board can have at most 200 cards." });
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
