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
import { usePreferences } from "@/preferences/PreferencesProvider";
import type { MessageKey } from "@/i18n";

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

const SUGGESTIONS: MessageKey[] = ["chat.suggestion1", "chat.suggestion2", "chat.suggestion3"];

/** setTimeout cannot wait longer than this (about 24.8 days). */
const MAX_TIMEOUT_MS = 2 ** 31 - 1;

/** The reset time (a UTC midnight) in the user's local time, e.g. "08:00". */
const formatResetTime = (resetsAt: string, locale: string) =>
  new Date(resetsAt).toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit" });

export const ChatSidebar = ({
  isOpen,
  onClose,
  onBoardUpdate,
}: ChatSidebarProps) => {
  const { locale, t } = usePreferences();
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
  const resetTime = usage ? formatResetTime(usage.resetsAt, locale) : null;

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
        locale,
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
      if (err instanceof ChatError && err.status === 503) {
        setError(t("chat.busy"));
      } else {
        setError(err instanceof Error ? err.message : t("chat.sendFailed"));
      }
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
      setError(err instanceof Error ? err.message : t("chat.undoFailed"));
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
      aria-label={t("chat.label")}
      className="chat fixed inset-y-0 right-0 z-50 flex w-full max-w-[420px] flex-col border-l border-(--line) bg-(--card)/95 shadow-(--shadow-pop) backdrop-blur transition-all duration-300 sm:w-[420px]"
    >
      {/* Sidebar Header */}
      <div className="chat-head flex items-center justify-between border-b border-(--line) p-6">
        <h2 className="flex items-center gap-2 font-display text-xl font-semibold text-(--ink)">
          <span className="dot h-2 w-2 rounded-full bg-(--marker)" aria-hidden="true" />
          {t("chat.title")}
        </h2>
        <button
          type="button"
          onClick={onClose}
          aria-label={t("chat.close")}
          className="flex h-9 w-9 items-center justify-center rounded-(--radius-small) border border-(--line) text-(--ink-muted) transition hover:bg-(--field) hover:text-(--ink) focus:outline-none focus:ring-2 focus:ring-(--focus)"
        >
          ✕
        </button>
      </div>

      {/* Daily quota */}
      <div className="quota flex items-center justify-between gap-3 border-b border-(--line) bg-(--field) px-6 py-2 text-[10px] font-semibold uppercase tracking-wider text-(--ink-muted)">
        <span
          data-testid="chat-usage"
          className={quotaExhausted ? "text-(--danger-ink)" : "text-(--ink)"}
        >
          {usage
            ? t("chat.usageLeft", { left: usage.remainingToday, limit: usage.dailyLimit })
            : t("chat.usageDefault", { limit: DEFAULT_CHAT_LIMITS.dailyLimit })}
        </span>
        {resetTime ? <span>{t("chat.resetsAt", { time: resetTime })}</span> : null}
      </div>

      {/* Messages Thread */}
      <div className="flex-1 overflow-y-auto p-6">
        {messages.length === 0 ? (
          <div className="flex flex-col gap-4 text-center">
            <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-(--radius-card) bg-(--field) text-(--link) font-display text-lg font-bold border border-(--line)">
              AI
            </div>
            <div>
              <p className="font-display font-semibold text-(--ink)">
                {t("chat.emptyTitle")}
              </p>
              <p className="mt-1 text-xs text-(--ink-muted)">
                {t("chat.emptyBody")}
              </p>
            </div>

            <div className="mt-4 flex flex-col gap-2 text-left">
              <span className="text-[10px] font-semibold uppercase tracking-wider text-(--ink-muted)">
                {t("chat.suggested")}
              </span>
              {SUGGESTIONS.map((key) => (
                <button
                  key={key}
                  type="button"
                  onClick={() => handleSend(t(key))}
                  disabled={inputDisabled}
                  className="rounded-(--radius-small) border border-(--line) bg-(--field) p-3 text-left text-xs text-(--ink) transition hover:border-(--link) hover:bg-(--card) focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--focus)_22%,transparent)] disabled:cursor-not-allowed disabled:opacity-50 disabled:hover:border-(--line) disabled:hover:bg-(--field)"
                >
                  {t(key)}
                </button>
              ))}
            </div>
          </div>
        ) : (
          <div className="flex flex-col gap-4">
            {droppedCount > 0 ? (
              <p className="text-center text-[10px] font-semibold uppercase tracking-wider text-(--ink-muted)">
                {t("chat.olderDropped")}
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
                  className={`msg max-w-[85%] rounded-(--radius-card) px-4 py-3 text-sm ${
                    msg.role === "user"
                      ? "user bg-(--accent) text-(--accent-ink) shadow-sm"
                      : "ai border border-(--line) bg-(--field) text-(--ink) shadow-sm"
                  }`}
                >
                  <p className="whitespace-pre-wrap leading-relaxed">
                    {msg.content}
                  </p>
                  {msg.notice ? (
                    <p
                      role="note"
                      className="mt-2 rounded-(--radius-small) border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-800"
                    >
                      {msg.notice}
                    </p>
                  ) : null}
                  {msg.hasBoardUpdate ? (
                    <div className="mt-2 flex items-center justify-between gap-3 border-t border-(--line) pt-1.5 text-[10px] font-semibold uppercase tracking-wider text-(--accent)">
                      <span className="flex items-center gap-1.5">
                        <span className="h-1.5 w-1.5 rounded-full bg-(--marker)" />
                        {msg.undoState === "undone" ? t("chat.changeUndone") : t("chat.boardUpdated")}
                      </span>
                      {msg.id === latestBoardChangeId && !msg.undoState ? (
                        <button
                          type="button"
                          onClick={() => handleUndo(msg.id)}
                          disabled={undoingId !== null || isSending}
                          aria-label={t("chat.undoLabel")}
                          className="rounded-lg border border-(--line) bg-(--card) px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-(--accent) transition hover:border-(--accent) focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--accent)_30%,transparent)] disabled:opacity-50"
                        >
                          {undoingId === msg.id ? t("chat.undoing") : t("chat.undo")}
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
                  className="flex items-center gap-2 rounded-(--radius-card) border border-(--line) bg-(--field) px-4 py-3 text-xs text-(--ink-muted) shadow-sm"
                >
                  <span className="h-2 w-2 animate-ping rounded-full bg-(--link)" />
                  <span>{t("chat.thinking")}</span>
                </div>
              </div>
            ) : null}

            {error ? (
              <div
                role="alert"
                className="rounded-(--radius-small) border border-(--danger-line) bg-(--danger-bg) p-3 text-xs text-(--danger-ink)"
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
        className="border-t border-(--line) bg-(--card)/80 p-4"
      >
        {quotaExhausted ? (
          <p
            role="status"
            className="mb-3 rounded-(--radius-small) border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-800"
          >
            {t("chat.quotaUsed", { limit: usage?.dailyLimit ?? DEFAULT_CHAT_LIMITS.dailyLimit, time: resetTime ?? "" })}
          </p>
        ) : null}
        <div className="flex gap-2">
          <input
            type="text"
            value={input}
            onChange={(e) => setInput(e.target.value)}
            disabled={inputDisabled}
            maxLength={messageMaxChars}
            aria-label={t("chat.inputLabel")}
            aria-describedby={counterId}
            placeholder={
              quotaExhausted
                ? t("chat.placeholderLimit")
                : t("chat.placeholder")
            }
            className="flex-1 rounded-(--radius-card) border border-(--line) bg-(--field) px-4 py-3 text-sm text-(--ink) transition focus:border-(--link) focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--focus)_22%,transparent)] disabled:opacity-60"
          />
          <button
            type="submit"
            disabled={inputDisabled || undoingId !== null || !input.trim()}
            className="send rounded-(--radius-card) bg-(--accent) px-5 py-3 text-xs font-semibold uppercase tracking-wider text-(--accent-ink) shadow-sm transition hover:opacity-95 focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--accent)_40%,transparent)] disabled:opacity-50"
          >
            {t("chat.send")}
          </button>
        </div>
        <div className="mt-2 flex items-center justify-between gap-3 px-1">
          <p className="text-[10px] font-semibold uppercase tracking-wider text-(--ink-muted)">
            {t("chat.historyNote", { count: historyMaxMessages })}
          </p>
          <CharCounter id={counterId} length={input.length} max={messageMaxChars} />
        </div>
      </form>
    </aside>
  );
};
