import type { ChatMessage } from "./api";

// Board size limits. These mirror the backend's BoardLimitsOptions defaults
// (backend/src/KanbanStudio.Api/Limits/BoardLimitsOptions.cs); keep them in sync.
// The server is the source of truth: it rejects a board that breaks them with 422.
export const MAX_COLUMNS = 10;
export const MAX_CARDS = 200;
export const ID_MAX = 64;
export const COLUMN_TITLE_MAX = 100;
export const CARD_TITLE_MAX = 200;
export const CARD_DETAILS_MAX = 2000;

// AI chat limits. These mirror the backend's AiLimitsOptions defaults
// (backend/src/KanbanStudio.Api/Limits/AiLimitsOptions.cs) and are only used
// until GET /api/chat/usage has loaded the server's actual values.
export const DEFAULT_CHAT_LIMITS = {
  messageMaxChars: 2000,
  historyMaxMessages: 20,
  historyMaxTotalChars: 10000,
  dailyLimit: 50,
} as const;

/**
 * Keeps the most recent messages that fit both limits, dropping the oldest first.
 * Stops at the first message that does not fit, so the kept history is contiguous.
 */
export function trimChatHistory(
  messages: ChatMessage[],
  maxMessages: number,
  maxTotalChars: number
): ChatMessage[] {
  const kept: ChatMessage[] = [];
  let totalChars = 0;
  for (let i = messages.length - 1; i >= 0 && kept.length < maxMessages; i--) {
    const message = messages[i];
    if (totalChars + message.content.length > maxTotalChars) {
      break;
    }
    totalChars += message.content.length;
    kept.unshift(message);
  }
  return kept;
}
