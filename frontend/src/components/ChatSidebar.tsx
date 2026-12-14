import { useEffect, useId, useRef, useState } from "react";
import {
  ApiError,
  ChatError,
  fetchChatUsage,
  sendChatMessage,
  undoAiBoardChange,
  type ChatMessage,
  type ChatUsage,
} from "@/lib/api";
import type { BoardData } from "@/lib/kanban";
import { DEFAULT_CHAT_LIMITS, trimChatHistory } from "@/lib/limits";
import { CharCounter } from "@/components/CharCounter";

export interface ChatSidebarProps {
  isOpen: boolean;
  onClose: () => void;
  onBoardUpdate: (board: BoardData) => void;
}

interface DisplayMessage extends ChatMessage {
  id: string;
  hasBoardUpdate?: boolean;
  /** A non-error note from the server, e.g. the AI's board change was not saved. */
  notice?: string;
  /** The board change was undone, or can no longer be undone. */
  undoState?: "undone" | "unavailable";
}

const SUGGESTIONS = [
  "Add a card 'Prepare demo slides' to Backlog",
  "Move 'Align roadmap themes' to In Progress",
  "What cards do I have in Progress?",
];

/** setTimeout cannot wait longer than this (about 24.8 days). */
const MAX_TIMEOUT_MS = 2 ** 31 - 1;

/** The reset time (a UTC midnight) in the user's local time, e.g. "08:00". */
const formatResetTime = (resetsAt: string) =>
  new Date(resetsAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });

export const ChatSidebar = ({
  isOpen,
  onClose,
  onBoardUpdate,
}: ChatSidebarProps) => {
  const [messages, setMessages] = useState<DisplayMessage[]>([]);
  const [input, setInput] = useState("");
  const [isSending, setIsSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [usage, setUsage] = useState<ChatUsage | null>(null);
  const [undoingId, setUndoingId] = useState<string | null>(null);

  const messagesEndRef = useRef<HTMLDivElement>(null);
  const counterId = useId();

  const messageMaxChars = usage?.messageMaxChars ?? DEFAULT_CHAT_LIMITS.messageMaxChars;
  const historyMaxMessages =
    usage?.historyMaxMessages ?? DEFAULT_CHAT_LIMITS.historyMaxMessages;
  const historyMaxTotalChars =
    usage?.historyMaxTotalChars ?? DEFAULT_CHAT_LIMITS.historyMaxTotalChars;
  const quotaExhausted = usage !== null && usage.remainingToday <= 0;
  const resetTime = usage ? formatResetTime(usage.resetsAt) : null;

  // What the next request will carry as history, and how many older messages it leaves out.
  const nextHistory = trimChatHistory(
    messages.map((m) => ({ role: m.role, content: m.content })),
    historyMaxMessages,
    historyMaxTotalChars
  );
  const droppedCount = messages.length - nextHistory.length;

  // Only the most recent AI board change can be undone: the server keeps one level.
  const latestBoardChangeId = [...messages].reverse().find((m) => m.hasBoardUpdate)?.id;

  useEffect(() => {
    if (isOpen) {
      messagesEndRef.current?.scrollIntoView?.({ behavior: "smooth" });
    }
  }, [messages, isSending, isOpen]);

  // Load the quota each time the sidebar opens. If it fails, the default limits apply.
  useEffect(() => {
    if (!isOpen) {
      return;
    }
    let active = true;
    fetchChatUsage()
      .then((loaded) => {
        if (active) setUsage(loaded);
      })
      .catch(() => {});
    return () => {
      active = false;
    };
  }, [isOpen]);

  // When the daily quota is used up, reload it once it resets so the chat unlocks by itself.
  useEffect(() => {
    if (!isOpen || !usage || usage.remainingToday > 0) {
      return;
    }
    const delay = Date.parse(usage.resetsAt) - Date.now() + 1000;
    if (!Number.isFinite(delay) || delay > MAX_TIMEOUT_MS) {
      return;
    }
    const timer = setTimeout(() => {
      fetchChatUsage().then(setUsage).catch(() => {});
    }, Math.max(delay, 0));
    return () => clearTimeout(timer);
  }, [isOpen, usage]);

  const handleSend = async (textToSend: string) => {
    const trimmed = textToSend.trim();
    if (!trimmed || isSending || quotaExhausted || trimmed.length > messageMaxChars) {
      return;
    }

    const userMsg: DisplayMessage = {
      id: `msg-${Date.now()}-user`,
      role: "user",
      content: trimmed,
    };

    setMessages((prev) => [...prev, userMsg]);
    setInput("");
    setIsSending(true);
    setError(null);

    try {
      const response = await sendChatMessage({
        message: trimmed,
        history: nextHistory,
      });

      const assistantMsg: DisplayMessage = {
        id: `msg-${Date.now()}-assistant`,
        role: "assistant",
        content: response.reply,
        hasBoardUpdate: !!response.board,
        notice: response.notice || undefined,
      };

      setMessages((prev) => [...prev, assistantMsg]);
      if (response.usage) {
        setUsage(response.usage);
      }

      if (response.board) {
        onBoardUpdate(response.board);
      }
    } catch (err) {
      if (err instanceof ChatError && err.usage) {
        setUsage(err.usage);
      }
      setError(err instanceof Error ? err.message : "Failed to contact AI");
    } finally {
      setIsSending(false);
    }
  };

  const setUndoState = (messageId: string, undoState: DisplayMessage["undoState"]) =>
    setMessages((prev) =>
      prev.map((m) => (m.id === messageId ? { ...m, undoState } : m))
    );

  const handleUndo = async (messageId: string) => {
    setUndoingId(messageId);
    setError(null);
    try {
      const restored = await undoAiBoardChange();
      onBoardUpdate(restored);
      setUndoState(messageId, "undone");
    } catch (err) {
      if (err instanceof ApiError && err.status === 404) {
        // Nothing left to undo on the server (e.g. the board was reset): hide the button.
        setUndoState(messageId, "unavailable");
      }
      setError(err instanceof Error ? err.message : "Failed to undo the AI change");
    } finally {
      setUndoingId(null);
    }
  };

  const handleSubmit = (e: React.FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    handleSend(input);
  };

  if (!isOpen) {
    return null;
  }

  const inputDisabled = isSending || quotaExhausted;

  return (
    <aside
      aria-label="AI Chat Sidebar"
      className="fixed inset-y-0 right-0 z-50 flex w-full max-w-[420px] flex-col border-l border-[var(--stroke)] bg-white/95 shadow-[-10px_0_30px_rgba(3,33,71,0.08)] backdrop-blur transition-all duration-300 sm:w-[420px]"
    >
      {/* Sidebar Header */}
      <div className="flex items-center justify-between border-b border-[var(--stroke)] p-6">
        <div>
          <div className="flex items-center gap-2">
            <span className="h-2 w-2 rounded-full bg-[var(--accent-yellow)]" />
            <span className="text-[10px] font-semibold uppercase tracking-[0.25em] text-[var(--gray-text)]">
              AI Assistant
            </span>
          </div>
          <h2 className="mt-1 font-display text-xl font-semibold text-[var(--navy-dark)]">
            Kanban Copilot
          </h2>
        </div>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close AI Assistant"
          className="flex h-9 w-9 items-center justify-center rounded-xl border border-[var(--stroke)] text-[var(--gray-text)] transition hover:bg-[var(--surface)] hover:text-[var(--navy-dark)] focus:outline-none focus:ring-2 focus:ring-[var(--primary-blue)]"
        >
          ✕
        </button>
      </div>

      {/* Daily quota */}
      <div className="flex items-center justify-between gap-3 border-b border-[var(--stroke)] bg-[var(--surface)] px-6 py-2 text-[10px] font-semibold uppercase tracking-wider text-[var(--gray-text)]">
        <span
          data-testid="chat-usage"
          className={quotaExhausted ? "text-red-600" : "text-[var(--navy-dark)]"}
        >
          {usage
            ? `AI requests left today: ${usage.remainingToday} / ${usage.dailyLimit}`
            : `Daily limit: ${DEFAULT_CHAT_LIMITS.dailyLimit} AI requests`}
        </span>
        {resetTime ? <span>Resets at {resetTime}</span> : null}
      </div>

      {/* Messages Thread */}
      <div className="flex-1 overflow-y-auto p-6">
        {messages.length === 0 ? (
          <div className="flex flex-col gap-4 text-center">
            <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-[var(--surface)] text-[var(--primary-blue)] font-display text-lg font-bold border border-[var(--stroke)]">
              AI
            </div>
            <div>
              <p className="font-display font-semibold text-[var(--navy-dark)]">
                Ask me to manage your board
              </p>
              <p className="mt-1 text-xs text-[var(--gray-text)]">
                I can create cards, move them between stages, edit descriptions, or summarize progress.
              </p>
            </div>

            <div className="mt-4 flex flex-col gap-2 text-left">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-[var(--gray-text)]">
                Suggested prompts:
              </span>
              {SUGGESTIONS.map((suggestion) => (
                <button
                  key={suggestion}
                  type="button"
                  onClick={() => handleSend(suggestion)}
                  disabled={inputDisabled}
                  className="rounded-xl border border-[var(--stroke)] bg-[var(--surface)] p-3 text-left text-xs text-[var(--navy-dark)] transition hover:border-[var(--primary-blue)] hover:bg-white focus:outline-none focus:ring-2 focus:ring-[var(--primary-blue)]/20 disabled:cursor-not-allowed disabled:opacity-50 disabled:hover:border-[var(--stroke)] disabled:hover:bg-[var(--surface)]"
                >
                  {suggestion}
                </button>
              ))}
            </div>
          </div>
        ) : (
          <div className="flex flex-col gap-4">
            {droppedCount > 0 ? (
              <p className="text-center text-[10px] font-semibold uppercase tracking-wider text-[var(--gray-text)]">
                Older messages are no longer sent to the AI
              </p>
            ) : null}

            {messages.map((msg) => (
              <div
                key={msg.id}
                className={`flex flex-col ${
                  msg.role === "user" ? "items-end" : "items-start"
                }`}
              >
                <div
                  className={`max-w-[85%] rounded-2xl px-4 py-3 text-sm ${
                    msg.role === "user"
                      ? "bg-[var(--primary-blue)] text-white shadow-sm"
                      : "border border-[var(--stroke)] bg-[var(--surface)] text-[var(--navy-dark)] shadow-sm"
                  }`}
                >
                  <p className="whitespace-pre-wrap leading-relaxed">
                    {msg.content}
                  </p>
                  {msg.notice ? (
                    <p
                      role="note"
                      className="mt-2 rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-800"
                    >
                      {msg.notice}
                    </p>
                  ) : null}
                  {msg.hasBoardUpdate ? (
                    <div className="mt-2 flex items-center justify-between gap-3 border-t border-black/5 pt-1.5 text-[10px] font-semibold uppercase tracking-wider text-[var(--secondary-purple)]">
                      <span className="flex items-center gap-1.5">
                        <span className="h-1.5 w-1.5 rounded-full bg-[var(--accent-yellow)]" />
                        {msg.undoState === "undone" ? "Change undone" : "Board updated"}
                      </span>
                      {msg.id === latestBoardChangeId && !msg.undoState ? (
                        <button
                          type="button"
                          onClick={() => handleUndo(msg.id)}
                          disabled={undoingId !== null || isSending}
                          aria-label="Undo AI board change"
                          className="rounded-lg border border-[var(--stroke)] bg-white px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-[var(--secondary-purple)] transition hover:border-[var(--secondary-purple)] focus:outline-none focus:ring-2 focus:ring-[var(--secondary-purple)]/30 disabled:opacity-50"
                        >
                          {undoingId === msg.id ? "Undoing..." : "Undo"}
                        </button>
                      ) : null}
                    </div>
                  ) : null}
                </div>
              </div>
            ))}

            {isSending ? (
              <div className="flex flex-col items-start">
                <div
                  aria-live="polite"
                  className="flex items-center gap-2 rounded-2xl border border-[var(--stroke)] bg-[var(--surface)] px-4 py-3 text-xs text-[var(--gray-text)] shadow-sm"
                >
                  <span className="h-2 w-2 animate-ping rounded-full bg-[var(--primary-blue)]" />
                  <span>Thinking...</span>
                </div>
              </div>
            ) : null}

            {error ? (
              <div
                role="alert"
                className="rounded-xl border border-red-200 bg-red-50 p-3 text-xs text-red-700"
              >
                {error}
              </div>
            ) : null}

            <div ref={messagesEndRef} />
          </div>
        )}
      </div>

      {/* Input Form */}
      <form
        onSubmit={handleSubmit}
        className="border-t border-[var(--stroke)] bg-white/80 p-4"
      >
        {quotaExhausted ? (
          <p
            role="status"
            className="mb-3 rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-800"
          >
            You have used all {usage?.dailyLimit} AI requests for today. The limit
            resets at {resetTime}.
          </p>
        ) : null}
        <div className="flex gap-2">
          <input
            type="text"
            value={input}
            onChange={(e) => setInput(e.target.value)}
            disabled={inputDisabled}
            maxLength={messageMaxChars}
            aria-label="Message to AI"
            aria-describedby={counterId}
            placeholder={
              quotaExhausted
                ? "Daily AI limit reached"
                : "Ask AI to update cards or answer questions..."
            }
            className="flex-1 rounded-2xl border border-[var(--stroke)] bg-[var(--surface)] px-4 py-3 text-sm text-[var(--navy-dark)] transition focus:border-[var(--primary-blue)] focus:outline-none focus:ring-2 focus:ring-[var(--primary-blue)]/20 disabled:opacity-60"
          />
          <button
            type="submit"
            disabled={inputDisabled || undoingId !== null || !input.trim()}
            className="rounded-2xl bg-[var(--secondary-purple)] px-5 py-3 text-xs font-semibold uppercase tracking-wider text-white shadow-sm transition hover:opacity-95 focus:outline-none focus:ring-2 focus:ring-[var(--secondary-purple)]/40 disabled:opacity-50"
          >
            Send
          </button>
        </div>
        <div className="mt-2 flex items-center justify-between gap-3 px-1">
          <p className="text-[10px] font-semibold uppercase tracking-wider text-[var(--gray-text)]">
            AI sees your last {historyMaxMessages} messages
          </p>
          <CharCounter id={counterId} length={input.length} max={messageMaxChars} />
        </div>
      </form>
    </aside>
  );
};
