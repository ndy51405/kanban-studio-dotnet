import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { ChatSidebar } from "@/components/ChatSidebar";
import type { ChatUsage } from "@/lib/api";
import { initialData, type BoardData } from "@/lib/kanban";
import { PreferencesProvider } from "@/preferences/PreferencesProvider";
import { PREFERENCES_STORAGE_KEY } from "@/preferences/preferences";

const RESETS_AT = "2099-01-02T00:00:00Z";

const makeUsage = (overrides: Partial<ChatUsage> = {}): ChatUsage => ({
  usedToday: 2,
  dailyLimit: 50,
  remainingToday: 48,
  resetsAt: RESETS_AT,
  messageMaxChars: 2000,
  historyMaxMessages: 20,
  historyMaxTotalChars: 10000,
  ...overrides,
});

type MockResponse = { ok?: boolean; status?: number; body: unknown };

/**
 * Routes fetch by URL: GET /api/chat/usage answers with `usage`; POST /api/chat and
 * POST /api/kanban/undo-ai answer with the queued responses, in order.
 */
const mockApi = ({
  usage = makeUsage(),
  chat = [],
  undo = [],
}: {
  usage?: ChatUsage;
  chat?: MockResponse[];
  undo?: MockResponse[];
} = {}) => {
  const toResponse = ({ ok = true, status = ok ? 200 : 500, body }: MockResponse) =>
    ({ ok, status, json: async () => body }) as Response;

  return vi.spyOn(global, "fetch").mockImplementation(async (url) => {
    const path = typeof url === "string" ? url : url.toString();
    if (path === "/api/chat/usage") {
      return toResponse({ body: usage });
    }
    const queue = path === "/api/chat" ? chat : path === "/api/kanban/undo-ai" ? undo : null;
    const next = queue?.shift();
    if (!next) {
      throw new Error(`Unexpected request to ${path}`);
    }
    return toResponse(next);
  });
};

const chatBodies = () =>
  vi
    .mocked(global.fetch)
    .mock.calls.filter(([url]) => url === "/api/chat")
    .map(([, init]) => JSON.parse(init?.body as string));

const renderSidebar = (onBoardUpdate = vi.fn()) =>
  render(<ChatSidebar isOpen={true} onClose={vi.fn()} onBoardUpdate={onBoardUpdate} />);

const send = async (text: string) => {
  await userEvent.type(screen.getByLabelText("Message to AI"), text);
  await userEvent.click(screen.getByRole("button", { name: /send/i }));
};

const renamedBoard = (title: string): BoardData => ({
  ...initialData,
  columns: [{ ...initialData.columns[0], title }, ...initialData.columns.slice(1)],
});

describe("ChatSidebar", () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.restoreAllMocks();
  });

  it("renders nothing when isOpen is false", () => {
    mockApi();
    const { container } = render(
      <ChatSidebar isOpen={false} onClose={vi.fn()} onBoardUpdate={vi.fn()} />
    );
    expect(container).toBeEmptyDOMElement();
    expect(global.fetch).not.toHaveBeenCalled();
  });

  it("renders header, suggestions, input, and close button when isOpen is true", async () => {
    mockApi();
    renderSidebar();

    expect(screen.getByRole("heading", { name: "Kanban Copilot" })).toBeInTheDocument();
    expect(screen.getByPlaceholderText(/Ask AI to update cards/i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /send/i })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Close AI Assistant" })).toBeInTheDocument();
    expect(screen.getByText(/Suggested prompts:/i)).toBeInTheDocument();
    expect(await screen.findByText("AI requests left today: 48 / 50")).toBeInTheDocument();
  });

  it("calls onClose when clicking close button", async () => {
    mockApi();
    const handleClose = vi.fn();
    render(<ChatSidebar isOpen={true} onClose={handleClose} onBoardUpdate={vi.fn()} />);

    await userEvent.click(screen.getByRole("button", { name: "Close AI Assistant" }));
    expect(handleClose).toHaveBeenCalledTimes(1);
  });

  it("sends a chat message and renders assistant reply without board update", async () => {
    mockApi({
      chat: [{ body: { reply: "You have 5 columns on your board.", board: null } }],
    });
    const handleBoardUpdate = vi.fn();
    renderSidebar(handleBoardUpdate);

    await send("What columns do I have?");

    expect(screen.getByText("What columns do I have?")).toBeInTheDocument();
    expect(
      await screen.findByText("You have 5 columns on your board.")
    ).toBeInTheDocument();
    expect(handleBoardUpdate).not.toHaveBeenCalled();
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/chat",
      expect.objectContaining({
        method: "POST",
        body: expect.stringContaining('"message":"What columns do I have?"'),
      })
    );
    expect(screen.queryByRole("button", { name: /undo/i })).not.toBeInTheDocument();
  });

  it("sends a message that modifies the board, calls onBoardUpdate, and shows badge", async () => {
    const updatedBoard = renamedBoard("New Ideas");
    mockApi({
      chat: [
        {
          body: {
            reply: "I have renamed the Backlog column to New Ideas.",
            board: updatedBoard,
          },
        },
      ],
    });
    const handleBoardUpdate = vi.fn();
    renderSidebar(handleBoardUpdate);

    await send("Rename Backlog to New Ideas");

    expect(
      await screen.findByText("I have renamed the Backlog column to New Ideas.")
    ).toBeInTheDocument();
    expect(screen.getByText(/Board updated/i)).toBeInTheDocument();
    expect(handleBoardUpdate).toHaveBeenCalledWith(updatedBoard);
  });

  it.each([
    ["en", "The AI is busy right now. Please try again shortly."],
    ["zh-TW", "AI 目前忙碌中，請稍後再試。"],
  ])("shows a localized message when the AI is busy (%s)", async (locale, expected) => {
    window.localStorage.setItem(PREFERENCES_STORAGE_KEY, JSON.stringify({ locale }));
    mockApi({
      chat: [{ ok: false, status: 503, body: { detail: "Server detail", usage: makeUsage() } }],
    });
    render(
      <PreferencesProvider>
        <ChatSidebar isOpen={true} onClose={vi.fn()} onBoardUpdate={vi.fn()} />
      </PreferencesProvider>
    );

    await userEvent.type(screen.getByRole("textbox"), "Hello{Enter}");

    expect(await screen.findByText(expected)).toBeInTheDocument();
    expect(screen.queryByText("Server detail")).not.toBeInTheDocument();
  });

  it("displays error message when AI request fails", async () => {
    mockApi({ chat: [{ ok: false, body: { detail: "AI service unavailable" } }] });
    renderSidebar();

    await send("Hello");

    expect(await screen.findByRole("alert")).toHaveTextContent("AI service unavailable");
  });

  describe("message length", () => {
    it("limits the input to messageMaxChars and shows a live counter", async () => {
      mockApi({ usage: makeUsage({ messageMaxChars: 10 }) });
      renderSidebar();
      const input = screen.getByLabelText("Message to AI");

      // The default limit applies until the usage has loaded.
      expect(input).toHaveAttribute("maxLength", "2000");
      expect(screen.getByText("0 / 2000")).toBeInTheDocument();

      await screen.findByText("0 / 10");
      expect(input).toHaveAttribute("maxLength", "10");

      await userEvent.type(input, "Hello");
      expect(screen.getByText("5 / 10")).toHaveClass("text-(--ink-muted)");

      await userEvent.type(input, " the");
      expect(screen.getByText("9 / 10")).toHaveClass("text-amber-600");

      // Typing past the limit is cut off by maxLength.
      await userEvent.type(input, "re, friend");
      expect(input).toHaveValue("Hello ther");
      expect(screen.getByText("10 / 10")).toHaveClass("text-(--danger-ink)");
    });
  });

  describe("daily quota", () => {
    it("shows the remaining count and when it resets, in local time", async () => {
      mockApi();
      renderSidebar();

      expect(await screen.findByText("AI requests left today: 48 / 50")).toBeInTheDocument();
      const localReset = new Date(RESETS_AT).toLocaleTimeString([], {
        hour: "2-digit",
        minute: "2-digit",
      });
      expect(screen.getByText(`Resets at ${localReset}`)).toBeInTheDocument();
    });

    it("updates the remaining count from each reply", async () => {
      mockApi({
        chat: [
          {
            body: {
              reply: "Done.",
              usage: makeUsage({ usedToday: 3, remainingToday: 47 }),
            },
          },
        ],
      });
      renderSidebar();
      await screen.findByText("AI requests left today: 48 / 50");

      await send("Hi");

      expect(await screen.findByText("AI requests left today: 47 / 50")).toBeInTheDocument();
    });

    it("updates the remaining count from an error response that carries usage", async () => {
      mockApi({
        chat: [
          {
            ok: false,
            status: 429,
            body: {
              detail: "You have used today's AI requests.",
              usage: makeUsage({ usedToday: 50, remainingToday: 0 }),
            },
          },
        ],
      });
      renderSidebar();
      await screen.findByText("AI requests left today: 48 / 50");

      await send("Hi");

      expect(await screen.findByRole("alert")).toHaveTextContent(
        "You have used today's AI requests."
      );
      expect(screen.getByText("AI requests left today: 0 / 50")).toBeInTheDocument();
      expect(screen.getByLabelText("Message to AI")).toBeDisabled();
    });

    it("disables the input, send and suggestions when no requests are left", async () => {
      mockApi({ usage: makeUsage({ usedToday: 50, remainingToday: 0 }) });
      renderSidebar();

      expect(await screen.findByRole("status")).toHaveTextContent(
        /used all 50 AI requests for today.*resets at/i
      );
      expect(screen.getByLabelText("Message to AI")).toBeDisabled();
      expect(screen.getByRole("button", { name: /send/i })).toBeDisabled();
      expect(
        screen.getByRole("button", { name: /Add a card 'Prepare demo slides'/i })
      ).toBeDisabled();
    });
  });

  describe("history", () => {
    it("shows how many messages the AI sees", async () => {
      mockApi({ usage: makeUsage({ historyMaxMessages: 6 }) });
      renderSidebar();
      expect(await screen.findByText("AI sees your last 6 messages")).toBeInTheDocument();
    });

    it("sends only the most recent messages that fit historyMaxMessages", async () => {
      mockApi({
        usage: makeUsage({ historyMaxMessages: 2 }),
        chat: [
          { body: { reply: "r1" } },
          { body: { reply: "r2" } },
        ],
      });
      renderSidebar();
      await screen.findByText("AI sees your last 2 messages");

      await send("m1");
      await screen.findByText("r1");
      expect(screen.queryByText(/older messages are no longer sent/i)).not.toBeInTheDocument();

      await send("m2");
      await screen.findByText("r2");

      expect(chatBodies()).toEqual([
        { message: "m1", history: [], locale: "en" },
        {
          message: "m2",
          history: [
            { role: "user", content: "m1" },
            { role: "assistant", content: "r1" },
          ],
          locale: "en",
        },
      ]);
      // Four messages now, of which the next request carries the last two.
      expect(screen.getByText(/older messages are no longer sent/i)).toBeInTheDocument();
    });

    it("drops the oldest messages to stay within historyMaxTotalChars", async () => {
      mockApi({
        usage: makeUsage({ historyMaxTotalChars: 12 }),
        chat: [
          { body: { reply: "reply-one" } },
          { body: { reply: "ok" } },
        ],
      });
      renderSidebar();
      await screen.findByText("AI requests left today: 48 / 50");

      await send("first-msg");
      await screen.findByText("reply-one");
      await send("next");
      await screen.findByText("ok");

      // "first-msg" (9) + "reply-one" (9) is over 12 characters, so only the reply goes.
      expect(chatBodies()[1]).toEqual({
        message: "next",
        history: [{ role: "assistant", content: "reply-one" }],
        locale: "en",
      });
    });
  });

  it("shows a notice from the reply as a note on the assistant message", async () => {
    mockApi({
      chat: [
        {
          body: {
            reply: "I tried to add the card.",
            board: null,
            notice: "The AI's board change broke a limit and was not saved.",
          },
        },
      ],
    });
    renderSidebar();

    await send("Add 500 cards");

    expect(await screen.findByRole("note")).toHaveTextContent(
      "The AI's board change broke a limit and was not saved."
    );
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  describe("undo", () => {
    it("restores the board and marks the message as undone", async () => {
      const restored = renamedBoard("Restored");
      mockApi({
        chat: [{ body: { reply: "Renamed.", board: renamedBoard("New Ideas") } }],
        undo: [{ body: restored }],
      });
      const handleBoardUpdate = vi.fn();
      renderSidebar(handleBoardUpdate);

      await send("Rename Backlog");
      await userEvent.click(
        await screen.findByRole("button", { name: "Undo AI board change" })
      );

      await screen.findByText(/Change undone/i);
      expect(global.fetch).toHaveBeenCalledWith(
        "/api/kanban/undo-ai",
        expect.objectContaining({ method: "POST" })
      );
      expect(handleBoardUpdate).toHaveBeenLastCalledWith(restored);
      expect(
        screen.queryByRole("button", { name: "Undo AI board change" })
      ).not.toBeInTheDocument();
    });

    it("offers undo only on the latest board-changing message", async () => {
      mockApi({
        chat: [
          { body: { reply: "First change.", board: renamedBoard("One") } },
          { body: { reply: "Second change.", board: renamedBoard("Two") } },
          { body: { reply: "Just an answer.", board: null } },
        ],
      });
      renderSidebar();

      await send("change one");
      await screen.findByText("First change.");
      await send("change two");
      await screen.findByText("Second change.");
      await send("question");
      await screen.findByText("Just an answer.");

      const undoButtons = screen.getAllByRole("button", { name: "Undo AI board change" });
      expect(undoButtons).toHaveLength(1);
      const secondMessage = screen.getByText("Second change.").parentElement!;
      expect(within(secondMessage).getByRole("button", { name: /undo/i })).toBe(
        undoButtons[0]
      );
    });

    it("shows an error and hides the button when there is nothing to undo", async () => {
      mockApi({
        chat: [{ body: { reply: "Renamed.", board: renamedBoard("New Ideas") } }],
        undo: [{ ok: false, status: 404, body: { detail: "There is no AI change to undo." } }],
      });
      const handleBoardUpdate = vi.fn();
      renderSidebar(handleBoardUpdate);

      await send("Rename Backlog");
      fireEvent.click(await screen.findByRole("button", { name: "Undo AI board change" }));

      expect(await screen.findByRole("alert")).toHaveTextContent(
        "There is no AI change to undo."
      );
      await waitFor(() =>
        expect(
          screen.queryByRole("button", { name: "Undo AI board change" })
        ).not.toBeInTheDocument()
      );
      expect(handleBoardUpdate).toHaveBeenCalledTimes(1);
    });
  });
});
